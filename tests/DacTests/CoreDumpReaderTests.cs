using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using CoreReader;
using Xunit;

namespace DacTests;

/// <summary>
/// Tests for CoreDumpReader: PT_NOTE segment parsing for threads, auxv, and file mappings.
/// Uses synthetic ELF core dump files with embedded NOTE segments.
/// </summary>
public class CoreDumpReaderTests : IDisposable
{
    private readonly List<string> _tempFiles = [];

    public void Dispose()
    {
        foreach (var f in _tempFiles)
        {
            try { File.Delete(f); } catch { }
        }
    }

    private string WriteTempElf(byte[] data)
    {
        string path = Path.Combine(Path.GetTempPath(), $"coretest_{Guid.NewGuid():N}.bin");
        File.WriteAllBytes(path, data);
        _tempFiles.Add(path);
        return path;
    }

    private static void WriteStruct<T>(byte[] dest, int offset, T value) where T : unmanaged
    {
        MemoryMarshal.Write(dest.AsSpan(offset), in value);
    }

    private static int Align4(int value) => (value + 3) & ~3;

    /// <summary>
    /// Builds a note entry (header + name + descriptor) and returns the bytes.
    /// </summary>
    private static byte[] BuildNote(ElfNoteType type, string name, byte[] descriptor)
    {
        byte[] nameBytes = Encoding.ASCII.GetBytes(name + '\0');
        int nameAligned = Align4(nameBytes.Length);
        int descAligned = Align4(descriptor.Length);
        int headerSize = Unsafe.SizeOf<ElfNoteHeader>();
        int totalSize = headerSize + nameAligned + descAligned;

        byte[] data = new byte[totalSize];
        WriteStruct(data, 0, new ElfNoteHeader
        {
            NameSize = (uint)nameBytes.Length,
            DescSize = (uint)descriptor.Length,
            Type = type,
        });
        Array.Copy(nameBytes, 0, data, headerSize, nameBytes.Length);
        Array.Copy(descriptor, 0, data, headerSize + nameAligned, descriptor.Length);
        return data;
    }

    private static byte[] BuildPrStatusDescriptor(uint threadId, uint processId, short signal, ulong rip = 0, ulong rsp = 0)
    {
        var prstatus = new ElfPrStatusX64
        {
            CurrentSignal = signal,
            Pid = threadId,
            PGrp = processId,
            Registers = new ElfRegSetX64
            {
                Rip = rip,
                Rsp = rsp,
            },
        };

        byte[] data = new byte[Unsafe.SizeOf<ElfPrStatusX64>()];
        WriteStruct(data, 0, prstatus);
        return data;
    }

    private static byte[] BuildAuxvDescriptor(params (ulong type, ulong value)[] entries)
    {
        int entrySize = Unsafe.SizeOf<ElfAuxv64>();
        // +1 for the null terminator entry
        byte[] data = new byte[(entries.Length + 1) * entrySize];
        for (int i = 0; i < entries.Length; i++)
        {
            WriteStruct(data, i * entrySize, new ElfAuxv64
            {
                Type = entries[i].type,
                Value = entries[i].value,
            });
        }
        // Last entry is null terminator (already zeroed)
        return data;
    }

    private static byte[] BuildFileTableDescriptor(ulong pageSize, params (ulong start, ulong stop, ulong pageOffset, string path)[] files)
    {
        int headerSize = Unsafe.SizeOf<ElfFileTableHeader64>();
        int entrySize = Unsafe.SizeOf<ElfFileTableEntry64>();

        // Build the strings portion
        var stringsBuilder = new List<byte>();
        foreach (var f in files)
        {
            stringsBuilder.AddRange(Encoding.UTF8.GetBytes(f.path));
            stringsBuilder.Add(0); // null terminator
        }
        byte[] strings = stringsBuilder.ToArray();

        int totalSize = headerSize + files.Length * entrySize + strings.Length;
        byte[] data = new byte[totalSize];

        WriteStruct(data, 0, new ElfFileTableHeader64
        {
            EntryCount = (ulong)files.Length,
            PageSize = pageSize,
        });

        for (int i = 0; i < files.Length; i++)
        {
            WriteStruct(data, headerSize + i * entrySize, new ElfFileTableEntry64
            {
                Start = files[i].start,
                Stop = files[i].stop,
                PageOffset = files[i].pageOffset,
            });
        }

        Array.Copy(strings, 0, data, headerSize + files.Length * entrySize, strings.Length);
        return data;
    }

    /// <summary>
    /// Builds a minimal ELF core dump with a PT_NOTE segment containing the given notes.
    /// </summary>
    private byte[] BuildCoreWithNotes(params byte[][] notes)
    {
        int headerSize = Unsafe.SizeOf<Elf64Header>();
        int phEntrySize = Unsafe.SizeOf<Elf64ProgramHeader>();

        // Compute total note data size
        int noteDataSize = 0;
        foreach (var n in notes) noteDataSize += n.Length;

        // Layout: [ELF header] [program headers (1 NOTE)] [note data]
        long phOffset = headerSize;
        long noteDataOffset = phOffset + phEntrySize;
        long totalSize = noteDataOffset + noteDataSize;

        byte[] data = new byte[totalSize];

        // Write ELF header
        WriteStruct(data, 0, new Elf64Header_Writable
        {
            Magic = Elf64Header.ElfMagic,
            Class = ElfClass.Class64,
            Data = ElfData.LittleEndian,
            Version = 1,
            Type = ElfType.Core,
            Machine = ElfMachine.EM_X86_64,
            ElfVersion = 1,
            ProgramHeaderOffset = (ulong)phOffset,
            HeaderSize = (ushort)headerSize,
            ProgramHeaderEntrySize = (ushort)phEntrySize,
            ProgramHeaderCount = 1,
        });

        // Write PT_NOTE program header
        WriteStruct(data, (int)phOffset, new Elf64ProgramHeader
        {
            Type = ElfProgramHeaderType.Note,
            Flags = ElfProgramHeaderFlags.Readable,
            FileOffset = (ulong)noteDataOffset,
            FileSize = (ulong)noteDataSize,
            VirtualSize = (ulong)noteDataSize,
        });

        // Write note data
        int offset = (int)noteDataOffset;
        foreach (var n in notes)
        {
            Array.Copy(n, 0, data, offset, n.Length);
            offset += n.Length;
        }

        return data;
    }

    [Fact]
    public void ParsesSingleThread()
    {
        var prstatusNote = BuildNote(ElfNoteType.PrStatus, "CORE",
            BuildPrStatusDescriptor(threadId: 1234, processId: 5678, signal: 11, rip: 0x7fff0000, rsp: 0x7ffe0000));

        byte[] elf = BuildCoreWithNotes(prstatusNote);
        string path = WriteTempElf(elf);

        using var elfReader = ElfReader.Open(path);
        var core = new CoreDumpReader(elfReader);

        Assert.Single(core.Threads);
        Assert.Equal(1234u, core.Threads[0].ThreadId);
        Assert.Equal(5678u, core.Threads[0].ProcessId);
        Assert.Equal(11, core.Threads[0].Signal);
        Assert.Equal(0x7fff0000UL, core.Threads[0].Registers.Rip);
        Assert.Equal(0x7ffe0000UL, core.Threads[0].Registers.Rsp);
    }

    [Fact]
    public void ParsesMultipleThreads()
    {
        var thread1 = BuildNote(ElfNoteType.PrStatus, "CORE",
            BuildPrStatusDescriptor(threadId: 100, processId: 42, signal: 6));
        var thread2 = BuildNote(ElfNoteType.PrStatus, "CORE",
            BuildPrStatusDescriptor(threadId: 101, processId: 42, signal: 0));
        var thread3 = BuildNote(ElfNoteType.PrStatus, "CORE",
            BuildPrStatusDescriptor(threadId: 102, processId: 42, signal: 0));

        byte[] elf = BuildCoreWithNotes(thread1, thread2, thread3);
        string path = WriteTempElf(elf);

        using var elfReader = ElfReader.Open(path);
        var core = new CoreDumpReader(elfReader);

        Assert.Equal(3, core.Threads.Count);
        Assert.Equal(100u, core.Threads[0].ThreadId);
        Assert.Equal(101u, core.Threads[1].ThreadId);
        Assert.Equal(102u, core.Threads[2].ThreadId);
        Assert.Equal(42u, core.ProcessId);
    }

    [Fact]
    public void ParsesAuxVector()
    {
        var auxvNote = BuildNote(ElfNoteType.Auxv, "CORE",
            BuildAuxvDescriptor(
                ((ulong)ElfAuxvType.PageSz, 4096),
                ((ulong)ElfAuxvType.Entry, 0x400000),
                ((ulong)ElfAuxvType.Base, 0x7f0000000000)));

        byte[] elf = BuildCoreWithNotes(auxvNote);
        string path = WriteTempElf(elf);

        using var elfReader = ElfReader.Open(path);
        var core = new CoreDumpReader(elfReader);

        Assert.Equal(3, core.AuxVector.Count);
        Assert.Equal(4096UL, core.AuxVector[(ulong)ElfAuxvType.PageSz]);
        Assert.Equal(0x400000UL, core.AuxVector[(ulong)ElfAuxvType.Entry]);
        Assert.Equal(0x7f0000000000UL, core.AuxVector[(ulong)ElfAuxvType.Base]);
    }

    [Fact]
    public void ParsesFileTable()
    {
        var fileNote = BuildNote(ElfNoteType.File, "CORE",
            BuildFileTableDescriptor(4096,
                (0x400000, 0x401000, 0, "/usr/bin/test"),
                (0x7f0000, 0x7f2000, 0, "/lib/x86_64-linux-gnu/libc.so.6")));

        byte[] elf = BuildCoreWithNotes(fileNote);
        string path = WriteTempElf(elf);

        using var elfReader = ElfReader.Open(path);
        var core = new CoreDumpReader(elfReader);

        Assert.Equal(2, core.MappedFiles.Count);

        Assert.Equal("/usr/bin/test", core.MappedFiles[0].FilePath);
        Assert.Equal(0x400000UL, core.MappedFiles[0].Start);
        Assert.Equal(0x401000UL, core.MappedFiles[0].End);
        Assert.Equal(0UL, core.MappedFiles[0].PageOffset);

        Assert.Equal("/lib/x86_64-linux-gnu/libc.so.6", core.MappedFiles[1].FilePath);
        Assert.Equal(0x7f0000UL, core.MappedFiles[1].Start);
        Assert.Equal(0x7f2000UL, core.MappedFiles[1].End);
    }

    [Fact]
    public void ParsesAllNoteTypesTogether()
    {
        var prstatus = BuildNote(ElfNoteType.PrStatus, "CORE",
            BuildPrStatusDescriptor(threadId: 999, processId: 1, signal: 11, rip: 0xDEAD));
        var auxv = BuildNote(ElfNoteType.Auxv, "CORE",
            BuildAuxvDescriptor(((ulong)ElfAuxvType.PageSz, 4096)));
        var files = BuildNote(ElfNoteType.File, "CORE",
            BuildFileTableDescriptor(4096,
                (0x1000, 0x2000, 0, "/bin/app")));

        byte[] elf = BuildCoreWithNotes(prstatus, auxv, files);
        string path = WriteTempElf(elf);

        using var elfReader = ElfReader.Open(path);
        var core = new CoreDumpReader(elfReader);

        Assert.Single(core.Threads);
        Assert.Equal(999u, core.Threads[0].ThreadId);
        Assert.Single(core.AuxVector);
        Assert.Single(core.MappedFiles);
        Assert.Equal("/bin/app", core.MappedFiles[0].FilePath);
    }

    [Fact]
    public void EmptyNoteSegment_NoThreads()
    {
        // Core with a PT_NOTE but no actual note entries
        byte[] elf = BuildCoreWithNotes();
        string path = WriteTempElf(elf);

        using var elfReader = ElfReader.Open(path);
        var core = new CoreDumpReader(elfReader);

        Assert.Empty(core.Threads);
        Assert.Empty(core.AuxVector);
        Assert.Empty(core.MappedFiles);
        Assert.Equal(0u, core.ProcessId);
    }

    [Fact]
    public void IgnoresNonCoreNotes()
    {
        // A note with name "GNU" should be ignored
        var gnuNote = BuildNote(ElfNoteType.PrStatus, "GNU",
            BuildPrStatusDescriptor(threadId: 1, processId: 1, signal: 0));
        var coreNote = BuildNote(ElfNoteType.PrStatus, "CORE",
            BuildPrStatusDescriptor(threadId: 2, processId: 1, signal: 0));

        byte[] elf = BuildCoreWithNotes(gnuNote, coreNote);
        string path = WriteTempElf(elf);

        using var elfReader = ElfReader.Open(path);
        var core = new CoreDumpReader(elfReader);

        Assert.Single(core.Threads);
        Assert.Equal(2u, core.Threads[0].ThreadId);
    }

    [Fact]
    public void AcceptsLinuxNamedNotes()
    {
        // NT_AUXV can come with either "CORE" or "LINUX" name
        var auxv = BuildNote(ElfNoteType.Auxv, "LINUX",
            BuildAuxvDescriptor(((ulong)ElfAuxvType.Base, 0x12345)));

        byte[] elf = BuildCoreWithNotes(auxv);
        string path = WriteTempElf(elf);

        using var elfReader = ElfReader.Open(path);
        var core = new CoreDumpReader(elfReader);

        Assert.Single(core.AuxVector);
        Assert.Equal(0x12345UL, core.AuxVector[(ulong)ElfAuxvType.Base]);
    }

    [Fact]
    public void ThrowsForNonCoreDump()
    {
        // Build a Shared type ELF (not Core)
        int headerSize = Unsafe.SizeOf<Elf64Header>();
        byte[] data = new byte[headerSize];
        WriteStruct(data, 0, new Elf64Header_Writable
        {
            Magic = Elf64Header.ElfMagic,
            Class = ElfClass.Class64,
            Data = ElfData.LittleEndian,
            Version = 1,
            Type = ElfType.Shared,
            Machine = ElfMachine.EM_X86_64,
            ElfVersion = 1,
            HeaderSize = (ushort)headerSize,
        });

        string path = WriteTempElf(data);
        using var elfReader = ElfReader.Open(path);

        Assert.Throws<ArgumentException>(() => new CoreDumpReader(elfReader));
    }

    [Fact]
    public void RegisterValues_AllPreserved()
    {
        // Verify all register fields survive the round-trip
        var regs = new ElfRegSetX64
        {
            R15 = 0x1111, R14 = 0x2222, R13 = 0x3333, R12 = 0x4444,
            Rbp = 0x5555, Rbx = 0x6666, R11 = 0x7777, R10 = 0x8888,
            R9 = 0x9999, R8 = 0xAAAA, Rax = 0xBBBB, Rcx = 0xCCCC,
            Rdx = 0xDDDD, Rsi = 0xEEEE, Rdi = 0xFFFF, OrigRax = 0x1010,
            Rip = 0x2020, CS = 0x33, EFlags = 0x202, Rsp = 0x4040,
            SS = 0x2B, FSBase = 0x5050, GSBase = 0x6060,
            DS = 0x0, ES = 0x0, FS = 0x0, GS = 0x0,
        };

        var prstatus = new ElfPrStatusX64
        {
            Pid = 42,
            PGrp = 1,
            Registers = regs,
        };

        byte[] desc = new byte[Unsafe.SizeOf<ElfPrStatusX64>()];
        WriteStruct(desc, 0, prstatus);
        var note = BuildNote(ElfNoteType.PrStatus, "CORE", desc);

        byte[] elf = BuildCoreWithNotes(note);
        string path = WriteTempElf(elf);

        using var elfReader = ElfReader.Open(path);
        var core = new CoreDumpReader(elfReader);

        var r = core.Threads[0].Registers;
        Assert.Equal(0x1111UL, r.R15);
        Assert.Equal(0x2222UL, r.R14);
        Assert.Equal(0x5555UL, r.Rbp);
        Assert.Equal(0x2020UL, r.Rip);
        Assert.Equal(0x4040UL, r.Rsp);
        Assert.Equal(0x202UL, r.EFlags);
        Assert.Equal(0x5050UL, r.FSBase);
    }

    [Fact]
    public void FileTableWithUnicodeFilenames()
    {
        var fileNote = BuildNote(ElfNoteType.File, "CORE",
            BuildFileTableDescriptor(4096,
                (0x1000, 0x2000, 0, "/tmp/tëst/app")));

        byte[] elf = BuildCoreWithNotes(fileNote);
        string path = WriteTempElf(elf);

        using var elfReader = ElfReader.Open(path);
        var core = new CoreDumpReader(elfReader);

        Assert.Single(core.MappedFiles);
        Assert.Equal("/tmp/tëst/app", core.MappedFiles[0].FilePath);
    }

    /// <summary>
    /// Writable version of Elf64Header for test construction.
    /// </summary>
    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct Elf64Header_Writable
    {
        public uint Magic;
        public ElfClass Class;
        public ElfData Data;
        public byte Version;
        public byte OsAbi;
        public ulong Padding;
        public ElfType Type;
        public ElfMachine Machine;
        public uint ElfVersion;
        public ulong EntryPoint;
        public ulong ProgramHeaderOffset;
        public ulong SectionHeaderOffset;
        public uint Flags;
        public ushort HeaderSize;
        public ushort ProgramHeaderEntrySize;
        public ushort ProgramHeaderCount;
        public ushort SectionHeaderEntrySize;
        public ushort SectionHeaderCount;
        public ushort SectionHeaderStringIndex;
    }
}
