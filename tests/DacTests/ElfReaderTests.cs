using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using CoreReader;
using Xunit;

namespace DacTests;

/// <summary>
/// Tests for ElfReader: ELF header, program header, and section header parsing.
/// Uses synthetic ELF files written to temp files to validate parsing logic.
/// </summary>
public class ElfReaderTests : IDisposable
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
        string path = Path.Combine(Path.GetTempPath(), $"elftest_{Guid.NewGuid():N}.bin");
        File.WriteAllBytes(path, data);
        _tempFiles.Add(path);
        return path;
    }

    /// <summary>
    /// Builds a minimal valid 64-bit ELF file in memory with the given program headers
    /// and section headers.
    /// </summary>
    private byte[] BuildElf(
        ElfType type = ElfType.Core,
        ElfMachine machine = ElfMachine.EM_X86_64,
        Elf64ProgramHeader[]? programHeaders = null,
        Elf64SectionHeader[]? sectionHeaders = null,
        byte[]? sectionStringTable = null,
        ushort shstrndx = 0)
    {
        programHeaders ??= [];
        sectionHeaders ??= [];

        int headerSize = Unsafe.SizeOf<Elf64Header>();
        int phEntrySize = Unsafe.SizeOf<Elf64ProgramHeader>();
        int shEntrySize = Unsafe.SizeOf<Elf64SectionHeader>();

        // Layout: [ELF header] [program headers] [section string table] [section headers]
        long phOffset = programHeaders.Length > 0 ? headerSize : 0;
        long strTabOffset = headerSize + programHeaders.Length * phEntrySize;
        int strTabLen = sectionStringTable?.Length ?? 0;
        long shOffset = sectionHeaders.Length > 0 ? strTabOffset + strTabLen : 0;
        long totalSize = sectionHeaders.Length > 0
            ? shOffset + sectionHeaders.Length * shEntrySize
            : strTabOffset + strTabLen;

        byte[] data = new byte[totalSize];

        // Write ELF header
        WriteStruct(data, 0, new Elf64Header_Writable
        {
            Magic = Elf64Header.ElfMagic,
            Class = ElfClass.Class64,
            Data = ElfData.LittleEndian,
            Version = 1,
            OsAbi = 0,
            Padding = 0,
            Type = type,
            Machine = machine,
            ElfVersion = 1,
            EntryPoint = 0,
            ProgramHeaderOffset = (ulong)phOffset,
            SectionHeaderOffset = (ulong)shOffset,
            Flags = 0,
            HeaderSize = (ushort)headerSize,
            ProgramHeaderEntrySize = (ushort)phEntrySize,
            ProgramHeaderCount = (ushort)programHeaders.Length,
            SectionHeaderEntrySize = (ushort)shEntrySize,
            SectionHeaderCount = (ushort)sectionHeaders.Length,
            SectionHeaderStringIndex = shstrndx,
        });

        // Write program headers
        for (int i = 0; i < programHeaders.Length; i++)
            WriteStruct(data, (int)phOffset + i * phEntrySize, programHeaders[i]);

        // Write section string table data
        if (sectionStringTable != null)
            Array.Copy(sectionStringTable, 0, data, strTabOffset, strTabLen);

        // Write section headers
        for (int i = 0; i < sectionHeaders.Length; i++)
            WriteStruct(data, (int)shOffset + i * shEntrySize, sectionHeaders[i]);

        return data;
    }

    private static void WriteStruct<T>(byte[] dest, int offset, T value) where T : unmanaged
    {
        MemoryMarshal.Write(dest.AsSpan(offset), in value);
    }

    [Fact]
    public void Open_ValidCoreFile_ParsesHeader()
    {
        byte[] elf = BuildElf(type: ElfType.Core, machine: ElfMachine.EM_X86_64);
        string path = WriteTempElf(elf);

        using var reader = ElfReader.Open(path);

        Assert.True(reader.Header.IsValid);
        Assert.Equal(ElfType.Core, reader.Header.Type);
        Assert.Equal(ElfMachine.EM_X86_64, reader.Machine);
        Assert.True(reader.IsCoreDump);
        Assert.Equal(path, reader.FilePath);
    }

    [Fact]
    public void Open_SharedObject_NotCoreDump()
    {
        byte[] elf = BuildElf(type: ElfType.Shared, machine: ElfMachine.EM_AARCH64);
        string path = WriteTempElf(elf);

        using var reader = ElfReader.Open(path);

        Assert.False(reader.IsCoreDump);
        Assert.Equal(ElfType.Shared, reader.Header.Type);
        Assert.Equal(ElfMachine.EM_AARCH64, reader.Machine);
    }

    [Fact]
    public void Open_InvalidMagic_Throws()
    {
        byte[] data = new byte[128];
        data[0] = 0xDE;
        data[1] = 0xAD;
        string path = WriteTempElf(data);

        Assert.Throws<InvalidDataException>(() => ElfReader.Open(path));
    }

    [Fact]
    public void Open_TooSmall_Throws()
    {
        byte[] data = [0x7F, (byte)'E', (byte)'L'];
        string path = WriteTempElf(data);

        Assert.ThrowsAny<Exception>(() => ElfReader.Open(path));
    }

    [Fact]
    public void ProgramHeaders_Parsed()
    {
        var phdr = new Elf64ProgramHeader
        {
            Type = ElfProgramHeaderType.Load,
            Flags = ElfProgramHeaderFlags.Readable | ElfProgramHeaderFlags.Executable,
            FileOffset = 0x1000,
            VirtualAddress = 0x400000,
            PhysicalAddress = 0x400000,
            FileSize = 0x2000,
            VirtualSize = 0x3000,
            Alignment = 0x1000,
        };

        byte[] elf = BuildElf(programHeaders: [phdr]);
        string path = WriteTempElf(elf);

        using var reader = ElfReader.Open(path);

        Assert.Single(reader.ProgramHeaders);
        var seg = reader.ProgramHeaders[0];
        Assert.Equal(ElfProgramHeaderType.Load, seg.Type);
        Assert.True(seg.IsReadable);
        Assert.True(seg.IsExecutable);
        Assert.False(seg.IsWritable);
        Assert.Equal(0x1000UL, seg.FileOffset);
        Assert.Equal(0x400000UL, seg.VirtualAddress);
        Assert.Equal(0x2000UL, seg.FileSize);
        Assert.Equal(0x3000UL, seg.VirtualSize);
    }

    [Fact]
    public void MultipleProgramHeaders_AllParsed()
    {
        var load = new Elf64ProgramHeader
        {
            Type = ElfProgramHeaderType.Load,
            Flags = ElfProgramHeaderFlags.Readable | ElfProgramHeaderFlags.Writable,
            FileOffset = 0x2000,
            VirtualAddress = 0x600000,
            FileSize = 0x1000,
            VirtualSize = 0x2000,
        };
        var note = new Elf64ProgramHeader
        {
            Type = ElfProgramHeaderType.Note,
            Flags = ElfProgramHeaderFlags.Readable,
            FileOffset = 0x3000,
            VirtualAddress = 0,
            FileSize = 0x500,
            VirtualSize = 0x500,
        };

        byte[] elf = BuildElf(programHeaders: [load, note]);
        string path = WriteTempElf(elf);

        using var reader = ElfReader.Open(path);

        Assert.Equal(2, reader.ProgramHeaders.Count);
        Assert.Equal(ElfProgramHeaderType.Load, reader.ProgramHeaders[0].Type);
        Assert.Equal(ElfProgramHeaderType.Note, reader.ProgramHeaders[1].Type);
    }

    [Fact]
    public void GetLoadSegments_ReturnsOnlyLoads_SortedByVAddr()
    {
        var load2 = new Elf64ProgramHeader
        {
            Type = ElfProgramHeaderType.Load,
            VirtualAddress = 0x800000,
            FileOffset = 0x3000,
            FileSize = 0x1000,
            VirtualSize = 0x1000,
        };
        var note = new Elf64ProgramHeader
        {
            Type = ElfProgramHeaderType.Note,
            FileOffset = 0x1000,
            FileSize = 0x100,
            VirtualSize = 0x100,
        };
        var load1 = new Elf64ProgramHeader
        {
            Type = ElfProgramHeaderType.Load,
            VirtualAddress = 0x400000,
            FileOffset = 0x2000,
            FileSize = 0x1000,
            VirtualSize = 0x1000,
        };

        byte[] elf = BuildElf(programHeaders: [load2, note, load1]);
        string path = WriteTempElf(elf);

        using var reader = ElfReader.Open(path);

        var loads = reader.GetLoadSegments();
        Assert.Equal(2, loads.Count);
        Assert.Equal(0x400000UL, loads[0].VirtualAddress);
        Assert.Equal(0x800000UL, loads[1].VirtualAddress);
    }

    [Fact]
    public void GetNoteSegments_ReturnsOnlyNotes()
    {
        var load = new Elf64ProgramHeader
        {
            Type = ElfProgramHeaderType.Load,
            VirtualAddress = 0x400000,
            FileOffset = 0x1000,
            FileSize = 0x1000,
            VirtualSize = 0x1000,
        };
        var note = new Elf64ProgramHeader
        {
            Type = ElfProgramHeaderType.Note,
            FileOffset = 0x2000,
            FileSize = 0x200,
            VirtualSize = 0x200,
        };

        byte[] elf = BuildElf(programHeaders: [load, note]);
        string path = WriteTempElf(elf);

        using var reader = ElfReader.Open(path);

        var notes = reader.GetNoteSegments();
        Assert.Single(notes);
        Assert.Equal(ElfProgramHeaderType.Note, notes[0].Type);
    }

    [Fact]
    public void NoProgramHeaders_ReturnsEmpty()
    {
        byte[] elf = BuildElf(programHeaders: []);
        string path = WriteTempElf(elf);

        using var reader = ElfReader.Open(path);

        Assert.Empty(reader.ProgramHeaders);
        Assert.Empty(reader.GetLoadSegments());
    }

    [Fact]
    public void SectionHeaders_ParsedWithNames()
    {
        // Build a string table: "\0.text\0.data\0"
        byte[] strTab = "\0.text\0.data\0"u8.ToArray();

        var nullSection = new Elf64SectionHeader(); // index 0 is always null
        var strTabSection = new Elf64SectionHeader
        {
            NameIndex = 0,
            Type = ElfSectionHeaderType.StrTab,
        };
        var textSection = new Elf64SectionHeader
        {
            NameIndex = 1, // ".text"
            Type = ElfSectionHeaderType.ProgBits,
            VirtualAddress = 0x400000,
            FileSize = 0x1000,
            Flags = 6, // SHF_ALLOC | SHF_EXECINSTR
        };
        var dataSection = new Elf64SectionHeader
        {
            NameIndex = 7, // ".data"
            Type = ElfSectionHeaderType.ProgBits,
            VirtualAddress = 0x600000,
            FileSize = 0x500,
            Flags = 3, // SHF_WRITE | SHF_ALLOC
        };

        // We need to compute the actual string table file offset.
        // Layout: [header=64] [strtab data] [4 section headers]
        int headerSize = Unsafe.SizeOf<Elf64Header>();
        int shEntrySize = Unsafe.SizeOf<Elf64SectionHeader>();
        long strTabFileOffset = headerSize; // right after ELF header
        long shOffset = strTabFileOffset + strTab.Length;

        // Update the strtab section header to point at the data
        strTabSection.FileOffset = (ulong)strTabFileOffset;
        strTabSection.FileSize = (ulong)strTab.Length;

        // Build the raw data manually since we need precise control over layout
        long totalSize = shOffset + 4 * shEntrySize;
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
            SectionHeaderOffset = (ulong)shOffset,
            HeaderSize = (ushort)headerSize,
            SectionHeaderEntrySize = (ushort)shEntrySize,
            SectionHeaderCount = 4,
            SectionHeaderStringIndex = 1, // section 1 is strtab
        });

        // Write string table data
        Array.Copy(strTab, 0, data, strTabFileOffset, strTab.Length);

        // Write section headers
        WriteStruct(data, (int)shOffset + 0 * shEntrySize, nullSection);
        WriteStruct(data, (int)shOffset + 1 * shEntrySize, strTabSection);
        WriteStruct(data, (int)shOffset + 2 * shEntrySize, textSection);
        WriteStruct(data, (int)shOffset + 3 * shEntrySize, dataSection);

        string path = WriteTempElf(data);
        using var reader = ElfReader.Open(path);

        Assert.Equal(4, reader.SectionHeaders.Count);
        Assert.Equal(".text", reader.SectionHeaders[2].Name);
        Assert.Equal(".data", reader.SectionHeaders[3].Name);
        Assert.Equal(ElfSectionHeaderType.ProgBits, reader.SectionHeaders[2].Type);
        Assert.Equal(0x400000UL, reader.SectionHeaders[2].VirtualAddress);
    }

    [Fact]
    public void NoSectionHeaders_ReturnsEmpty()
    {
        byte[] elf = BuildElf(sectionHeaders: []);
        string path = WriteTempElf(elf);

        using var reader = ElfReader.Open(path);

        Assert.Empty(reader.SectionHeaders);
    }

    [Fact]
    public void ReadBytes_ReadsCorrectData()
    {
        byte[] elf = BuildElf();
        string path = WriteTempElf(elf);

        using var reader = ElfReader.Open(path);

        // Read the ELF magic at offset 0
        Span<byte> buf = stackalloc byte[4];
        int read = reader.ReadBytes(0, buf);
        Assert.Equal(4, read);
        Assert.Equal(0x7F, buf[0]);
        Assert.Equal((byte)'E', buf[1]);
        Assert.Equal((byte)'L', buf[2]);
        Assert.Equal((byte)'F', buf[3]);
    }

    [Fact]
    public void ReadBytes_BeyondEnd_ReturnsZero()
    {
        byte[] elf = BuildElf();
        string path = WriteTempElf(elf);

        using var reader = ElfReader.Open(path);

        byte[] buf = new byte[4];
        int read = reader.ReadBytes(reader.FileLength + 100, buf);
        Assert.Equal(0, read);
    }

    [Fact]
    public void ReadStruct_ReadsHeader()
    {
        byte[] elf = BuildElf();
        string path = WriteTempElf(elf);

        using var reader = ElfReader.Open(path);

        var header = reader.Read<Elf64Header>(0);
        Assert.True(header.IsValid);
        Assert.Equal(ElfType.Core, header.Type);
    }

    [Fact]
    public void ThreadSafety_ConcurrentReads()
    {
        var phdr = new Elf64ProgramHeader
        {
            Type = ElfProgramHeaderType.Load,
            VirtualAddress = 0x400000,
            FileOffset = 0,
            FileSize = 0x100,
            VirtualSize = 0x100,
        };
        byte[] elf = BuildElf(programHeaders: [phdr]);
        string path = WriteTempElf(elf);

        using var reader = ElfReader.Open(path);

        // Run concurrent reads to verify thread safety (no exceptions)
        Parallel.For(0, 100, _ =>
        {
            byte[] buf = new byte[4];
            int read = reader.ReadBytes(0, buf);
            Assert.Equal(4, read);
            Assert.Equal(0x7F, buf[0]);
        });
    }

    [Fact]
    public void FileLength_Correct()
    {
        byte[] elf = BuildElf();
        string path = WriteTempElf(elf);

        using var reader = ElfReader.Open(path);

        Assert.Equal(elf.Length, reader.FileLength);
    }

    [Fact]
    public void GetSegments_FiltersCorrectly()
    {
        var load = new Elf64ProgramHeader { Type = ElfProgramHeaderType.Load };
        var note = new Elf64ProgramHeader { Type = ElfProgramHeaderType.Note };
        var dynamic = new Elf64ProgramHeader { Type = ElfProgramHeaderType.Dynamic };

        byte[] elf = BuildElf(programHeaders: [load, note, dynamic, load]);
        string path = WriteTempElf(elf);

        using var reader = ElfReader.Open(path);

        Assert.Equal(2, reader.GetSegments(ElfProgramHeaderType.Load).Count());
        Assert.Single(reader.GetSegments(ElfProgramHeaderType.Note));
        Assert.Single(reader.GetSegments(ElfProgramHeaderType.Dynamic));
        Assert.Empty(reader.GetSegments(ElfProgramHeaderType.Interp));
    }

    /// <summary>
    /// Writable version of Elf64Header for test construction.
    /// Must have identical layout to Elf64Header.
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
