using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using CoreReader;
using DacInterop;
using Xunit;

namespace DacTests;

/// <summary>
/// Tests for DataTarget: ICLRDataTarget/2/3 + IXCLRDataTarget3 COM callbacks
/// backed by a synthetic ELF core dump.
/// </summary>
public class DataTargetTests : IDisposable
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
        string path = Path.Combine(Path.GetTempPath(), $"dttest_{Guid.NewGuid():N}.bin");
        File.WriteAllBytes(path, data);
        _tempFiles.Add(path);
        return path;
    }

    private static void WriteStruct<T>(byte[] dest, int offset, T value) where T : unmanaged
    {
        MemoryMarshal.Write(dest.AsSpan(offset), in value);
    }

    private static int Align4(int value) => (value + 3) & ~3;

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

    private static byte[] BuildPrStatusDescriptor(uint threadId, uint processId, short signal,
        ulong rip = 0, ulong rsp = 0, ulong rax = 0, ulong rbx = 0, ulong rcx = 0, ulong rdx = 0)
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
                Rax = rax,
                Rbx = rbx,
                Rcx = rcx,
                Rdx = rdx,
            },
        };

        byte[] data = new byte[Unsafe.SizeOf<ElfPrStatusX64>()];
        WriteStruct(data, 0, prstatus);
        return data;
    }

    private static byte[] BuildFileTableDescriptor(ulong pageSize, params (ulong start, ulong stop, ulong pageOffset, string path)[] files)
    {
        int headerSize = Unsafe.SizeOf<ElfFileTableHeader64>();
        int entrySize = Unsafe.SizeOf<ElfFileTableEntry64>();

        var stringsBuilder = new List<byte>();
        foreach (var f in files)
        {
            stringsBuilder.AddRange(Encoding.UTF8.GetBytes(f.path));
            stringsBuilder.Add(0);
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
    /// Builds a core dump with PT_NOTE + PT_LOAD segments.
    /// </summary>
    private byte[] BuildCoreWithNotesAndLoads(byte[][] notes, (ulong va, byte[] data)[] loads)
    {
        int headerSize = Unsafe.SizeOf<Elf64Header>();
        int phEntrySize = Unsafe.SizeOf<Elf64ProgramHeader>();

        int noteDataSize = 0;
        foreach (var n in notes) noteDataSize += n.Length;

        int phCount = (notes.Length > 0 ? 1 : 0) + loads.Length;
        long phOffset = headerSize;
        long dataStart = phOffset + phCount * phEntrySize;

        // Layout: [ELF header] [program headers] [note data] [load segment data...]
        long noteOffset = dataStart;
        long currentOffset = noteOffset + noteDataSize;

        var phHeaders = new Elf64ProgramHeader[phCount];
        int phIdx = 0;

        // PT_NOTE header
        if (notes.Length > 0)
        {
            phHeaders[phIdx++] = new Elf64ProgramHeader
            {
                Type = ElfProgramHeaderType.Note,
                Flags = ElfProgramHeaderFlags.Readable,
                FileOffset = (ulong)noteOffset,
                FileSize = (ulong)noteDataSize,
                VirtualSize = (ulong)noteDataSize,
            };
        }

        // PT_LOAD headers
        var loadOffsets = new long[loads.Length];
        for (int i = 0; i < loads.Length; i++)
        {
            loadOffsets[i] = currentOffset;
            phHeaders[phIdx++] = new Elf64ProgramHeader
            {
                Type = ElfProgramHeaderType.Load,
                Flags = ElfProgramHeaderFlags.Readable | ElfProgramHeaderFlags.Writable,
                FileOffset = (ulong)currentOffset,
                VirtualAddress = loads[i].va,
                PhysicalAddress = loads[i].va,
                FileSize = (ulong)loads[i].data.Length,
                VirtualSize = (ulong)loads[i].data.Length,
                Alignment = 0x1000,
            };
            currentOffset += loads[i].data.Length;
        }

        long totalSize = currentOffset;
        byte[] elf = new byte[totalSize];

        // ELF header
        WriteStruct(elf, 0, new Elf64Header_Writable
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
            ProgramHeaderCount = (ushort)phCount,
        });

        // Program headers
        for (int i = 0; i < phCount; i++)
            WriteStruct(elf, (int)phOffset + i * phEntrySize, phHeaders[i]);

        // Note data
        int offset = (int)noteOffset;
        foreach (var n in notes)
        {
            Array.Copy(n, 0, elf, offset, n.Length);
            offset += n.Length;
        }

        // Load data
        for (int i = 0; i < loads.Length; i++)
            Array.Copy(loads[i].data, 0, elf, loadOffsets[i], loads[i].data.Length);

        return elf;
    }

    /// <summary>
    /// Creates a DataTarget from synthetic core data with threads, files, and memory.
    /// </summary>
    private (DataTarget dt, ElfReader elf) CreateDataTarget(
        (uint tid, uint pid, short signal, ulong rip, ulong rsp, ulong rax)[]? threads = null,
        (ulong start, ulong stop, ulong pageOffset, string path)[]? mappedFiles = null,
        (ulong va, byte[] data)[]? memoryRegions = null)
    {
        var notes = new List<byte[]>();

        if (threads != null)
        {
            foreach (var t in threads)
            {
                notes.Add(BuildNote(ElfNoteType.PrStatus, "CORE",
                    BuildPrStatusDescriptor(t.tid, t.pid, t.signal, t.rip, t.rsp, t.rax)));
            }
        }

        if (mappedFiles != null)
        {
            notes.Add(BuildNote(ElfNoteType.File, "CORE",
                BuildFileTableDescriptor(4096, mappedFiles)));
        }

        var loads = memoryRegions ?? [];

        byte[] elfData = BuildCoreWithNotesAndLoads(notes.ToArray(), loads);
        string path = WriteTempElf(elfData);

        var elfReader = ElfReader.Open(path);
        var core = new CoreDumpReader(elfReader);
        var memory = new MemoryReader(elfReader);
        var dt = new DataTarget(core, memory);

        return (dt, elfReader);
    }

    // =========================================================================
    // DataTarget managed API tests
    // =========================================================================

    [Fact]
    public void GetMachineType_ReturnsAmd64ForX86_64Core()
    {
        var (dt, elf) = CreateDataTarget();
        using var _ = elf;
        Assert.Equal(ImageFileMachine.AMD64, dt.GetMachineType());
    }

    [Fact]
    public void GetPointerSize_Returns8For64BitCore()
    {
        var (dt, elf) = CreateDataTarget();
        using var _ = elf;
        Assert.Equal(8, dt.GetPointerSize());
    }

    [Fact]
    public void GetImageBase_FindsMappedFile()
    {
        var (dt, elf) = CreateDataTarget(
            mappedFiles: [(0x7f000000, 0x7f001000, 0, "/usr/lib/libcoreclr.so")]);
        using var _ = elf;
        Assert.Equal(0x7f000000UL, dt.GetImageBase("libcoreclr.so"));
        Assert.Equal(0x7f000000UL, dt.GetImageBase("libcoreclr"));
    }

    [Fact]
    public void GetImageBase_ReturnsZeroForUnknownModule()
    {
        var (dt, elf) = CreateDataTarget(
            mappedFiles: [(0x7f000000, 0x7f001000, 0, "/usr/lib/libcoreclr.so")]);
        using var _ = elf;
        Assert.Equal(0UL, dt.GetImageBase("nonexistent.so"));
    }

    [Fact]
    public void ReadVirtual_ReadsFromMemoryRegion()
    {
        byte[] payload = [0xDE, 0xAD, 0xBE, 0xEF];
        var (dt, elf) = CreateDataTarget(
            memoryRegions: [(0x400000, payload)]);
        using var _ = elf;

        byte[] buf = new byte[4];
        bool ok = dt.ReadVirtual(0x400000, buf, out int bytesRead);
        Assert.True(ok);
        Assert.Equal(4, bytesRead);
        Assert.Equal(payload, buf);
    }

    [Fact]
    public void ReadVirtual_FailsForUnmappedAddress()
    {
        var (dt, elf) = CreateDataTarget(
            memoryRegions: [(0x400000, new byte[] { 0x01, 0x02 })]);
        using var _ = elf;

        byte[] buf = new byte[4];
        bool ok = dt.ReadVirtual(0xDEAD0000, buf, out int bytesRead);
        Assert.False(ok);
        Assert.Equal(0, bytesRead);
    }

    [Fact]
    public void GetThreadContext_FillsAmd64Context()
    {
        var (dt, elf) = CreateDataTarget(
            threads: [(42, 1, 11, 0x7fff0001, 0x7ffe0002, 0xAAAA)]);
        using var _ = elf;

        byte[] ctxBuf = new byte[Unsafe.SizeOf<Amd64Context>()];
        bool ok = dt.GetThreadContext(42, Amd64Context.CONTEXT_FULL, ctxBuf);
        Assert.True(ok);

        var ctx = MemoryMarshal.Read<Amd64Context>(ctxBuf);
        Assert.Equal(0x7fff0001UL, ctx.Rip);
        Assert.Equal(0x7ffe0002UL, ctx.Rsp);
        Assert.Equal(0xAAAAUL, ctx.Rax);
        Assert.True((ctx.ContextFlags & Amd64Context.CONTEXT_CONTROL) != 0);
        Assert.True((ctx.ContextFlags & Amd64Context.CONTEXT_INTEGER) != 0);
    }

    [Fact]
    public void GetThreadContext_ReturnsFalseForUnknownThread()
    {
        var (dt, elf) = CreateDataTarget(
            threads: [(42, 1, 11, 0x7fff0000, 0x7ffe0000, 0)]);
        using var _ = elf;

        byte[] ctxBuf = new byte[Unsafe.SizeOf<Amd64Context>()];
        bool ok = dt.GetThreadContext(9999, Amd64Context.CONTEXT_FULL, ctxBuf);
        Assert.False(ok);
    }

    [Fact]
    public void GetThreadContext_ReturnsFalseForTooSmallBuffer()
    {
        var (dt, elf) = CreateDataTarget(
            threads: [(42, 1, 11, 0x7fff0000, 0x7ffe0000, 0)]);
        using var _ = elf;

        byte[] ctxBuf = new byte[16]; // way too small
        bool ok = dt.GetThreadContext(42, Amd64Context.CONTEXT_FULL, ctxBuf);
        Assert.False(ok);
    }

    // =========================================================================
    // COM callable tests — verify the COM object responds to QI correctly
    // =========================================================================

    [Fact]
    public unsafe void CreateComCallable_ReturnsNonNull()
    {
        var (dt, elf) = CreateDataTarget();
        using var _ = elf;

        IntPtr pUnknown = dt.CreateComCallable();
        Assert.NotEqual(IntPtr.Zero, pUnknown);

        // Release the COM object
        ComHelpers.Release(pUnknown);
    }

    [Fact]
    public unsafe void ComCallable_QI_ICLRDataTarget_Succeeds()
    {
        var (dt, elf) = CreateDataTarget();
        using var _ = elf;

        IntPtr pUnknown = dt.CreateComCallable();
        try
        {
            IntPtr pTarget = ComHelpers.QueryInterface(pUnknown, DataTarget.IID_ICLRDataTarget);
            Assert.NotEqual(IntPtr.Zero, pTarget);
            ComHelpers.Release(pTarget);
        }
        finally
        {
            ComHelpers.Release(pUnknown);
        }
    }

    [Fact]
    public unsafe void ComCallable_QI_ICLRDataTarget2_Succeeds()
    {
        var (dt, elf) = CreateDataTarget();
        using var _ = elf;

        IntPtr pUnknown = dt.CreateComCallable();
        try
        {
            IntPtr pTarget = ComHelpers.QueryInterface(pUnknown, DataTarget.IID_ICLRDataTarget2);
            Assert.NotEqual(IntPtr.Zero, pTarget);
            ComHelpers.Release(pTarget);
        }
        finally
        {
            ComHelpers.Release(pUnknown);
        }
    }

    [Fact]
    public unsafe void ComCallable_QI_ICLRDataTarget3_Succeeds()
    {
        var (dt, elf) = CreateDataTarget();
        using var _ = elf;

        IntPtr pUnknown = dt.CreateComCallable();
        try
        {
            IntPtr pTarget = ComHelpers.QueryInterface(pUnknown, DataTarget.IID_ICLRDataTarget3);
            Assert.NotEqual(IntPtr.Zero, pTarget);
            ComHelpers.Release(pTarget);
        }
        finally
        {
            ComHelpers.Release(pUnknown);
        }
    }

    [Fact]
    public unsafe void ComCallable_QI_IXCLRDataTarget3_Succeeds()
    {
        var (dt, elf) = CreateDataTarget();
        using var _ = elf;

        IntPtr pUnknown = dt.CreateComCallable();
        try
        {
            IntPtr pTarget = ComHelpers.QueryInterface(pUnknown, DataTarget.IID_IXCLRDataTarget3);
            Assert.NotEqual(IntPtr.Zero, pTarget);
            ComHelpers.Release(pTarget);
        }
        finally
        {
            ComHelpers.Release(pUnknown);
        }
    }

    [Fact]
    public unsafe void ComCallable_QI_UnknownGuid_ReturnsZero()
    {
        var (dt, elf) = CreateDataTarget();
        using var _ = elf;

        IntPtr pUnknown = dt.CreateComCallable();
        try
        {
            Guid unknown = new("12345678-1234-1234-1234-123456789ABC");
            IntPtr pTarget = ComHelpers.QueryInterface(pUnknown, unknown);
            Assert.Equal(IntPtr.Zero, pTarget);
        }
        finally
        {
            ComHelpers.Release(pUnknown);
        }
    }

    // =========================================================================
    // COM vtable dispatch tests — call through the native vtable
    // =========================================================================

    [Fact]
    public unsafe void ComVtable_GetMachineType_ReturnsAmd64()
    {
        var (dt, elf) = CreateDataTarget();
        using var _ = elf;

        IntPtr pTarget = dt.CreateComCallable();
        IntPtr pICLR = ComHelpers.QueryInterface(pTarget, DataTarget.IID_ICLRDataTarget);
        ComHelpers.Release(pTarget);
        try
        {
            // Slot 3 = GetMachineType
            var getMachineType = (delegate* unmanaged<IntPtr, uint*, int>)ComHelpers.GetVTableSlot(pICLR, 3);
            uint machineType;
            int hr = getMachineType(pICLR, &machineType);
            Assert.Equal(HResult.S_OK, hr);
            Assert.Equal(ImageFileMachine.AMD64, (ushort)machineType);
        }
        finally
        {
            ComHelpers.Release(pICLR);
        }
    }

    [Fact]
    public unsafe void ComVtable_GetPointerSize_Returns8()
    {
        var (dt, elf) = CreateDataTarget();
        using var _ = elf;

        IntPtr pTarget = dt.CreateComCallable();
        IntPtr pICLR = ComHelpers.QueryInterface(pTarget, DataTarget.IID_ICLRDataTarget);
        ComHelpers.Release(pTarget);
        try
        {
            // Slot 4 = GetPointerSize
            var getPointerSize = (delegate* unmanaged<IntPtr, uint*, int>)ComHelpers.GetVTableSlot(pICLR, 4);
            uint ptrSize;
            int hr = getPointerSize(pICLR, &ptrSize);
            Assert.Equal(HResult.S_OK, hr);
            Assert.Equal(8u, ptrSize);
        }
        finally
        {
            ComHelpers.Release(pICLR);
        }
    }

    [Fact]
    public unsafe void ComVtable_ReadVirtual_ReadsData()
    {
        byte[] payload = [0xCA, 0xFE, 0xBA, 0xBE];
        var (dt, elf) = CreateDataTarget(
            memoryRegions: [(0x500000, payload)]);
        using var _ = elf;

        IntPtr pTarget = dt.CreateComCallable();
        IntPtr pICLR = ComHelpers.QueryInterface(pTarget, DataTarget.IID_ICLRDataTarget);
        ComHelpers.Release(pTarget);
        try
        {
            // Slot 6 = ReadVirtual
            var readVirtual = (delegate* unmanaged<IntPtr, ulong, byte*, uint, uint*, int>)ComHelpers.GetVTableSlot(pICLR, 6);
            byte[] buf = new byte[4];
            uint bytesRead;
            fixed (byte* pBuf = buf)
            {
                int hr = readVirtual(pICLR, 0x500000, pBuf, 4, &bytesRead);
                Assert.Equal(HResult.S_OK, hr);
                Assert.Equal(4u, bytesRead);
            }
            Assert.Equal(payload, buf);
        }
        finally
        {
            ComHelpers.Release(pICLR);
        }
    }

    [Fact]
    public unsafe void ComVtable_GetThreadContext_FillsContext()
    {
        var (dt, elf) = CreateDataTarget(
            threads: [(100, 1, 11, 0xDEADBEEF, 0xCAFEBABE, 0x1234)]);
        using var _ = elf;

        IntPtr pTarget = dt.CreateComCallable();
        IntPtr pICLR = ComHelpers.QueryInterface(pTarget, DataTarget.IID_ICLRDataTarget);
        ComHelpers.Release(pTarget);
        try
        {
            // Slot 11 = GetThreadContext
            var getThreadCtx = (delegate* unmanaged<IntPtr, uint, uint, int, byte*, int>)ComHelpers.GetVTableSlot(pICLR, 11);
            byte[] ctxBuf = new byte[Unsafe.SizeOf<Amd64Context>()];
            fixed (byte* pCtx = ctxBuf)
            {
                int hr = getThreadCtx(pICLR, 100, Amd64Context.CONTEXT_FULL, ctxBuf.Length, pCtx);
                Assert.Equal(HResult.S_OK, hr);
            }

            var ctx = MemoryMarshal.Read<Amd64Context>(ctxBuf);
            Assert.Equal(0xDEADBEEFUL, ctx.Rip);
            Assert.Equal(0xCAFEBABEUL, ctx.Rsp);
            Assert.Equal(0x1234UL, ctx.Rax);
        }
        finally
        {
            ComHelpers.Release(pICLR);
        }
    }

    [Fact]
    public unsafe void ComVtable_GetImageBase_FindsModule()
    {
        var (dt, elf) = CreateDataTarget(
            mappedFiles: [(0x7f100000, 0x7f200000, 0, "/opt/dotnet/shared/libcoreclr.so")]);
        using var _ = elf;

        IntPtr pTarget = dt.CreateComCallable();
        IntPtr pICLR = ComHelpers.QueryInterface(pTarget, DataTarget.IID_ICLRDataTarget);
        ComHelpers.Release(pTarget);
        try
        {
            // Slot 5 = GetImageBase
            var getImageBase = (delegate* unmanaged<IntPtr, IntPtr, ulong*, int>)ComHelpers.GetVTableSlot(pICLR, 5);
            IntPtr namePtr = Marshal.StringToHGlobalUni("libcoreclr.so");
            try
            {
                ulong baseAddr;
                int hr = getImageBase(pICLR, namePtr, &baseAddr);
                Assert.Equal(HResult.S_OK, hr);
                Assert.Equal(0x7f100000UL, baseAddr);
            }
            finally
            {
                Marshal.FreeHGlobal(namePtr);
            }
        }
        finally
        {
            ComHelpers.Release(pICLR);
        }
    }

    [Fact]
    public unsafe void ComVtable_WriteVirtual_ReturnsOK()
    {
        var (dt, elf) = CreateDataTarget();
        using var _ = elf;

        IntPtr pTarget = dt.CreateComCallable();
        IntPtr pICLR = ComHelpers.QueryInterface(pTarget, DataTarget.IID_ICLRDataTarget);
        ComHelpers.Release(pTarget);
        try
        {
            // Slot 7 = WriteVirtual — should succeed (no-op for dumps)
            var writeVirtual = (delegate* unmanaged<IntPtr, ulong, byte*, uint, uint*, int>)ComHelpers.GetVTableSlot(pICLR, 7);
            byte dummy = 0;
            uint written;
            int hr = writeVirtual(pICLR, 0, &dummy, 1, &written);
            Assert.Equal(HResult.S_OK, hr);
        }
        finally
        {
            ComHelpers.Release(pICLR);
        }
    }

    [Fact]
    public unsafe void ComVtable_Request_ReturnsNotImpl()
    {
        var (dt, elf) = CreateDataTarget();
        using var _ = elf;

        IntPtr pTarget = dt.CreateComCallable();
        IntPtr pICLR = ComHelpers.QueryInterface(pTarget, DataTarget.IID_ICLRDataTarget);
        ComHelpers.Release(pTarget);
        try
        {
            // Slot 13 = Request
            var request = (delegate* unmanaged<IntPtr, uint, uint, byte*, uint, byte*, int>)ComHelpers.GetVTableSlot(pICLR, 13);
            int hr = request(pICLR, 0, 0, null, 0, null);
            Assert.Equal(HResult.E_NOTIMPL, hr);
        }
        finally
        {
            ComHelpers.Release(pICLR);
        }
    }

    // =========================================================================
    // Amd64Context struct tests
    // =========================================================================

    [Fact]
    public void Amd64Context_FromElfRegisters_MapsAllGPRegisters()
    {
        var regs = new ElfRegSetX64
        {
            Rax = 1, Rcx = 2, Rdx = 3, Rbx = 4, Rsp = 5, Rbp = 6, Rsi = 7, Rdi = 8,
            R8 = 9, R9 = 10, R10 = 11, R11 = 12, R12 = 13, R13 = 14, R14 = 15, R15 = 16,
            Rip = 0x7fff1234, EFlags = 0x202, CS = 0x33, SS = 0x2B,
            DS = 0x0, ES = 0x0, FS = 0x63, GS = 0x0,
        };

        var ctx = new Amd64Context();
        ctx.FromElfRegisters(in regs);

        Assert.Equal(1UL, ctx.Rax);
        Assert.Equal(2UL, ctx.Rcx);
        Assert.Equal(3UL, ctx.Rdx);
        Assert.Equal(4UL, ctx.Rbx);
        Assert.Equal(5UL, ctx.Rsp);
        Assert.Equal(6UL, ctx.Rbp);
        Assert.Equal(7UL, ctx.Rsi);
        Assert.Equal(8UL, ctx.Rdi);
        Assert.Equal(9UL, ctx.R8);
        Assert.Equal(10UL, ctx.R9);
        Assert.Equal(11UL, ctx.R10);
        Assert.Equal(12UL, ctx.R11);
        Assert.Equal(13UL, ctx.R12);
        Assert.Equal(14UL, ctx.R13);
        Assert.Equal(15UL, ctx.R14);
        Assert.Equal(16UL, ctx.R15);
        Assert.Equal(0x7fff1234UL, ctx.Rip);
        Assert.Equal(0x202u, ctx.EFlags);
        Assert.Equal(0x33, ctx.SegCs);
        Assert.Equal(0x2B, ctx.SegSs);
        Assert.Equal(0x63, ctx.SegFs);
        Assert.True((ctx.ContextFlags & Amd64Context.CONTEXT_CONTROL) != 0);
        Assert.True((ctx.ContextFlags & Amd64Context.CONTEXT_INTEGER) != 0);
        Assert.True((ctx.ContextFlags & Amd64Context.CONTEXT_SEGMENTS) != 0);
    }

    // =========================================================================
    // Constructor validation
    // =========================================================================

    [Fact]
    public void Constructor_ThrowsOnNullCore()
    {
        Assert.Throws<ArgumentNullException>(() => new DataTarget(null!, new MemoryReader(ElfReader.Open(
            WriteTempElf(BuildCoreWithNotesAndLoads([], []))))));
    }

    [Fact]
    public void Constructor_ThrowsOnNullMemory()
    {
        var elfData = BuildCoreWithNotesAndLoads(
            [BuildNote(ElfNoteType.PrStatus, "CORE", BuildPrStatusDescriptor(1, 1, 0))],
            []);
        string path = WriteTempElf(elfData);
        var elfReader = ElfReader.Open(path);
        var core = new CoreDumpReader(elfReader);
        Assert.Throws<ArgumentNullException>(() => new DataTarget(core, null!));
    }

    // =========================================================================
    // Writable ELF header for test construction
    // =========================================================================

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
