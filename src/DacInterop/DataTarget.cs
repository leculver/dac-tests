using System.Collections;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using CoreReader;

namespace DacInterop;

/// <summary>
/// Windows-style AMD64 CONTEXT structure expected by the DAC's GetThreadContext.
/// The DAC on Linux still uses this Windows CONTEXT format internally.
/// Layout from runtime/src/coreclr/pal/inc/pal.h.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 16)]
public struct Amd64Context
{
    // Register parameter home addresses (6 x 8 = 48 bytes)
    public ulong P1Home, P2Home, P3Home, P4Home, P5Home, P6Home;

    // Control flags and MxCsr (4 + 4 = 8 bytes)
    public uint ContextFlags;
    public uint MxCsr;

    // Segment registers (6 x 2 = 12 bytes) + EFlags (4 bytes) = 16 bytes
    public ushort SegCs, SegDs, SegEs, SegFs, SegGs, SegSs;
    public uint EFlags;

    // Debug registers (6 x 8 = 48 bytes)
    public ulong Dr0, Dr1, Dr2, Dr3, Dr6, Dr7;

    // Integer registers (16 x 8 = 128 bytes)
    public ulong Rax, Rcx, Rdx, Rbx, Rsp, Rbp, Rsi, Rdi;
    public ulong R8, R9, R10, R11, R12, R13, R14, R15;

    // Program counter (8 bytes)
    public ulong Rip;

    // Floating point state — XMM_SAVE_AREA32 (512 bytes)
    public XmmSaveArea FltSave;

    // Vector registers (26 x 16 = 416 bytes) + VectorControl (8 bytes)
    public M128A VectorRegister00, VectorRegister01, VectorRegister02, VectorRegister03;
    public M128A VectorRegister04, VectorRegister05, VectorRegister06, VectorRegister07;
    public M128A VectorRegister08, VectorRegister09, VectorRegister10, VectorRegister11;
    public M128A VectorRegister12, VectorRegister13, VectorRegister14, VectorRegister15;
    public M128A VectorRegister16, VectorRegister17, VectorRegister18, VectorRegister19;
    public M128A VectorRegister20, VectorRegister21, VectorRegister22, VectorRegister23;
    public M128A VectorRegister24, VectorRegister25;
    public ulong VectorControl;

    // Debug control (4 x 8 = 32 bytes)
    public ulong DebugControl;
    public ulong LastBranchToRip;
    public ulong LastBranchFromRip;
    public ulong LastExceptionToRip;
    public ulong LastExceptionFromRip;

    // CONTEXT_FLAGS constants
    public const uint CONTEXT_AMD64 = 0x00100000;
    public const uint CONTEXT_CONTROL = CONTEXT_AMD64 | 0x01;
    public const uint CONTEXT_INTEGER = CONTEXT_AMD64 | 0x02;
    public const uint CONTEXT_SEGMENTS = CONTEXT_AMD64 | 0x04;
    public const uint CONTEXT_FLOATING_POINT = CONTEXT_AMD64 | 0x08;
    public const uint CONTEXT_DEBUG_REGISTERS = CONTEXT_AMD64 | 0x10;
    public const uint CONTEXT_FULL = CONTEXT_CONTROL | CONTEXT_INTEGER | CONTEXT_FLOATING_POINT;
    public const uint CONTEXT_ALL = CONTEXT_CONTROL | CONTEXT_INTEGER | CONTEXT_SEGMENTS | CONTEXT_FLOATING_POINT | CONTEXT_DEBUG_REGISTERS;

    /// <summary>
    /// Populates this CONTEXT from a Linux ELF register set (user_regs_struct).
    /// Only fills integer and control registers.
    /// </summary>
    public void FromElfRegisters(in ElfRegSetX64 regs)
    {
        ContextFlags = CONTEXT_CONTROL | CONTEXT_INTEGER | CONTEXT_SEGMENTS;

        // Integer registers
        Rax = regs.Rax;
        Rcx = regs.Rcx;
        Rdx = regs.Rdx;
        Rbx = regs.Rbx;
        Rsp = regs.Rsp;
        Rbp = regs.Rbp;
        Rsi = regs.Rsi;
        Rdi = regs.Rdi;
        R8 = regs.R8;
        R9 = regs.R9;
        R10 = regs.R10;
        R11 = regs.R11;
        R12 = regs.R12;
        R13 = regs.R13;
        R14 = regs.R14;
        R15 = regs.R15;

        // Control registers
        Rip = regs.Rip;
        EFlags = (uint)regs.EFlags;
        SegCs = (ushort)regs.CS;
        SegSs = (ushort)regs.SS;

        // Segment registers
        SegDs = (ushort)regs.DS;
        SegEs = (ushort)regs.ES;
        SegFs = (ushort)regs.FS;
        SegGs = (ushort)regs.GS;
    }
}

/// <summary>128-bit XMM register value.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct M128A
{
    public ulong Low;
    public long High;
}

/// <summary>
/// XMM_SAVE_AREA32 (FXSAVE format), 512 bytes.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public unsafe struct XmmSaveArea
{
    public ushort ControlWord;
    public ushort StatusWord;
    public byte TagWord;
    public byte Reserved1;
    public ushort ErrorOpcode;
    public uint ErrorOffset;
    public ushort ErrorSelector;
    public ushort Reserved2;
    public uint DataOffset;
    public ushort DataSelector;
    public ushort Reserved3;
    public uint MxCsr;
    public uint MxCsr_Mask;
    public fixed byte FloatRegisters[8 * 16]; // 8 x 128-bit ST/MM registers
    public fixed byte XmmRegisters[16 * 16];  // 16 x 128-bit XMM registers
    public fixed byte Reserved4[96];
}

/// <summary>
/// IMAGE_FILE_MACHINE constants used by GetMachineType.
/// </summary>
public static class ImageFileMachine
{
    public const ushort AMD64 = 0x8664;
    public const ushort I386 = 0x014c;
    public const ushort ARM = 0x01c4;
    public const ushort THUMB2 = 0x01c4;
    public const ushort ARM64 = 0xAA64;
}

/// <summary>
/// Implements ICLRDataTarget, ICLRDataTarget2, ICLRDataTarget3, and IXCLRDataTarget3
/// as a COM object backed by the ELF core reader. This is passed to CLRDataCreateInstance
/// as the callback the DAC uses to read memory, get thread context, etc.
///
/// Uses ComWrappers + ComInterfaceDispatch + [UnmanagedCallersOnly] pattern.
/// </summary>
public sealed class DataTarget : IDisposable
{
    // Interface GUIDs (from clrdata.idl and xclrdata.idl) — exposed for tests and DAC loading
    public static readonly Guid IID_ICLRDataTarget = new("3E11CCEE-D08B-43e5-AF01-32717A64DA03");
    public static readonly Guid IID_ICLRDataTarget2 = new("6d05fae3-189c-4630-a6dc-1c251e1c01ab");
    public static readonly Guid IID_ICLRDataTarget3 = new("a5664f95-0af4-4a1b-960e-2f3346b4214c");
    public static readonly Guid IID_IXCLRDataTarget3 = new("59d9b5e1-4a6f-4531-84c3-51d12da22fd4");

    /// <summary>Enable stderr tracing of DAC callback invocations for debugging.</summary>
#pragma warning disable CS0649 // Assigned externally for diagnostics
    internal static bool EnableTracing;
#pragma warning restore CS0649

    private readonly CoreDumpReader _core;
    private readonly MemoryReader _memory;
    private bool _disposed;

    /// <summary>The underlying core dump reader.</summary>
    public CoreDumpReader CoreDump => _core;

    /// <summary>The memory reader for virtual address translation.</summary>
    public MemoryReader Memory => _memory;

    public DataTarget(CoreDumpReader core, MemoryReader memory)
    {
        ArgumentNullException.ThrowIfNull(core);
        ArgumentNullException.ThrowIfNull(memory);
        _core = core;
        _memory = memory;
    }

    /// <summary>
    /// Creates a COM pointer for this DataTarget as ICLRDataTarget.
    /// The DAC's CLRDataCreateInstance expects an ICLRDataTarget*, not IUnknown*.
    /// We must QI for the specific interface to get the correct vtable pointer.
    /// Caller owns the returned pointer (already AddRef'd).
    /// </summary>
    public IntPtr CreateComCallable()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        IntPtr iUnk = DataTargetComWrappers.Instance.GetOrCreateComInterfaceForObject(this, CreateComInterfaceFlags.None);

        // QI for ICLRDataTarget — this returns a pointer with the ICLRDataTarget vtable
        Guid iid = IID_ICLRDataTarget;
        int hr = Marshal.QueryInterface(iUnk, in iid, out IntPtr iTarget);
        Marshal.Release(iUnk);

        if (hr != HResult.S_OK || iTarget == IntPtr.Zero)
            throw new InvalidOperationException($"Failed to QI for ICLRDataTarget: hr=0x{hr:X8}");

        return iTarget;
    }

    public void Dispose()
    {
        _disposed = true;
    }

    // === ICLRDataTarget methods ===

    public ushort GetMachineType()
    {
        return _core.Elf.Machine switch
        {
            ElfMachine.EM_X86_64 => ImageFileMachine.AMD64,
            ElfMachine.EM_386 => ImageFileMachine.I386,
            ElfMachine.EM_AARCH64 => ImageFileMachine.ARM64,
            ElfMachine.EM_ARM => ImageFileMachine.ARM,
            _ => 0,
        };
    }

    public int GetPointerSize()
    {
        return _core.Elf.Header.Class == ElfClass.Class64 ? 8 : 4;
    }

    public ulong GetImageBase(string imagePath)
    {
        // Strip to filename without extension for matching
        string target = Path.GetFileNameWithoutExtension(imagePath);

        foreach (var file in _core.MappedFiles)
        {
            string name = Path.GetFileNameWithoutExtension(file.FilePath);
            if (target.Equals(name, StringComparison.OrdinalIgnoreCase))
                return file.Start;
        }

        return 0;
    }

    public bool ReadVirtual(ulong address, Span<byte> buffer, out int bytesRead)
    {
        bytesRead = _memory.ReadMemory(address, buffer);
        return bytesRead > 0;
    }

    public bool GetThreadContext(uint threadId, uint contextFlags, Span<byte> contextBuffer)
    {
        // Find the thread in the core dump
        foreach (var thread in _core.Threads)
        {
            if (thread.ThreadId == threadId)
            {
                // Fill a Windows-style CONTEXT from the ELF register set
                if (contextBuffer.Length < Unsafe.SizeOf<Amd64Context>())
                    return false;

                Amd64Context ctx = default;
                var regs = thread.Registers;
                ctx.FromElfRegisters(in regs);
                MemoryMarshal.Write(contextBuffer, in ctx);
                return true;
            }
        }

        return false;
    }
}

/// <summary>
/// ComWrappers implementation that exposes a DataTarget as a COM object implementing
/// ICLRDataTarget, ICLRDataTarget2, ICLRDataTarget3, and IXCLRDataTarget3.
///
/// The DAC calls QueryInterface on this object to discover which interfaces are
/// available and then calls methods via vtable dispatch.
/// </summary>
internal sealed unsafe class DataTargetComWrappers : ComWrappers
{
    // Interface GUIDs from clrdata.idl and xclrdata.idl
    public static readonly Guid IID_ICLRDataTarget = new("3E11CCEE-D08B-43e5-AF01-32717A64DA03");
    public static readonly Guid IID_ICLRDataTarget2 = new("6d05fae3-189c-4630-a6dc-1c251e1c01ab");
    public static readonly Guid IID_ICLRDataTarget3 = new("a5664f95-0af4-4a1b-960e-2f3346b4214c");
    public static readonly Guid IID_IXCLRDataTarget3 = new("59d9b5e1-4a6f-4531-84c3-51d12da22fd4");

    public static DataTargetComWrappers Instance { get; } = new();

    private static readonly ComInterfaceEntry* s_entries = InitializeEntries();

    private static ComInterfaceEntry* InitializeEntries()
    {
        GetIUnknownImpl(out IntPtr qi, out IntPtr addRef, out IntPtr release);

        // We expose 4 interfaces: ICLRDataTarget, ICLRDataTarget2, ICLRDataTarget3,
        // and IXCLRDataTarget3 (inherits ICLRDataTarget2, adds GetMetaData).
        ComInterfaceEntry* entries = (ComInterfaceEntry*)RuntimeHelpers.AllocateTypeAssociatedMemory(
            typeof(DataTargetComWrappers), sizeof(ComInterfaceEntry) * 4);

        entries[0].IID = IID_ICLRDataTarget;
        entries[0].Vtable = ICLRDataTargetVtbl.Create(qi, addRef, release);

        entries[1].IID = IID_ICLRDataTarget2;
        entries[1].Vtable = ICLRDataTarget2Vtbl.Create(qi, addRef, release);

        entries[2].IID = IID_ICLRDataTarget3;
        entries[2].Vtable = ICLRDataTarget3Vtbl.Create(qi, addRef, release);

        entries[3].IID = IID_IXCLRDataTarget3;
        entries[3].Vtable = IXCLRDataTarget3Vtbl.Create(qi, addRef, release);

        return entries;
    }

    protected override ComInterfaceEntry* ComputeVtables(object obj, CreateComInterfaceFlags flags, out int count)
    {
        count = 4;
        return s_entries;
    }

    protected override object? CreateObject(IntPtr externalComObject, CreateObjectFlags flags)
    {
        throw new NotImplementedException();
    }

    protected override void ReleaseObjects(IEnumerable objects)
    {
    }

    // =========================================================================
    // ICLRDataTarget vtable (11 methods, slots 3-13)
    // =========================================================================
    private static class ICLRDataTargetVtbl
    {
        public static IntPtr Create(IntPtr qi, IntPtr addRef, IntPtr release)
        {
            IntPtr* vtbl = (IntPtr*)RuntimeHelpers.AllocateTypeAssociatedMemory(
                typeof(ICLRDataTargetVtbl), IntPtr.Size * 14);

            vtbl[0] = qi;
            vtbl[1] = addRef;
            vtbl[2] = release;
            vtbl[3] = (IntPtr)(delegate* unmanaged<IntPtr, uint*, int>)&GetMachineType;
            vtbl[4] = (IntPtr)(delegate* unmanaged<IntPtr, uint*, int>)&GetPointerSize;
            vtbl[5] = (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, ulong*, int>)&GetImageBase;
            vtbl[6] = (IntPtr)(delegate* unmanaged<IntPtr, ulong, byte*, uint, uint*, int>)&ReadVirtual;
            vtbl[7] = (IntPtr)(delegate* unmanaged<IntPtr, ulong, byte*, uint, uint*, int>)&WriteVirtual;
            vtbl[8] = (IntPtr)(delegate* unmanaged<IntPtr, uint, uint, ulong*, int>)&GetTLSValue;
            vtbl[9] = (IntPtr)(delegate* unmanaged<IntPtr, uint, uint, ulong, int>)&SetTLSValue;
            vtbl[10] = (IntPtr)(delegate* unmanaged<IntPtr, uint*, int>)&GetCurrentThreadID;
            vtbl[11] = (IntPtr)(delegate* unmanaged<IntPtr, uint, uint, int, byte*, int>)&GetThreadContext;
            vtbl[12] = (IntPtr)(delegate* unmanaged<IntPtr, uint, uint, byte*, int>)&SetThreadContext;
            vtbl[13] = (IntPtr)(delegate* unmanaged<IntPtr, uint, uint, byte*, uint, byte*, int>)&Request;

            return (IntPtr)vtbl;
        }
    }

    // =========================================================================
    // ICLRDataTarget2 vtable (ICLRDataTarget + 2 methods, slots 14-15)
    // =========================================================================
    private static class ICLRDataTarget2Vtbl
    {
        public static IntPtr Create(IntPtr qi, IntPtr addRef, IntPtr release)
        {
            IntPtr* vtbl = (IntPtr*)RuntimeHelpers.AllocateTypeAssociatedMemory(
                typeof(ICLRDataTarget2Vtbl), IntPtr.Size * 16);

            // ICLRDataTarget base methods (slots 0-13)
            vtbl[0] = qi;
            vtbl[1] = addRef;
            vtbl[2] = release;
            vtbl[3] = (IntPtr)(delegate* unmanaged<IntPtr, uint*, int>)&GetMachineType;
            vtbl[4] = (IntPtr)(delegate* unmanaged<IntPtr, uint*, int>)&GetPointerSize;
            vtbl[5] = (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, ulong*, int>)&GetImageBase;
            vtbl[6] = (IntPtr)(delegate* unmanaged<IntPtr, ulong, byte*, uint, uint*, int>)&ReadVirtual;
            vtbl[7] = (IntPtr)(delegate* unmanaged<IntPtr, ulong, byte*, uint, uint*, int>)&WriteVirtual;
            vtbl[8] = (IntPtr)(delegate* unmanaged<IntPtr, uint, uint, ulong*, int>)&GetTLSValue;
            vtbl[9] = (IntPtr)(delegate* unmanaged<IntPtr, uint, uint, ulong, int>)&SetTLSValue;
            vtbl[10] = (IntPtr)(delegate* unmanaged<IntPtr, uint*, int>)&GetCurrentThreadID;
            vtbl[11] = (IntPtr)(delegate* unmanaged<IntPtr, uint, uint, int, byte*, int>)&GetThreadContext;
            vtbl[12] = (IntPtr)(delegate* unmanaged<IntPtr, uint, uint, byte*, int>)&SetThreadContext;
            vtbl[13] = (IntPtr)(delegate* unmanaged<IntPtr, uint, uint, byte*, uint, byte*, int>)&Request;
            // ICLRDataTarget2 methods (slots 14-15)
            vtbl[14] = (IntPtr)(delegate* unmanaged<IntPtr, ulong, uint, uint, uint, ulong*, int>)&AllocVirtual;
            vtbl[15] = (IntPtr)(delegate* unmanaged<IntPtr, ulong, uint, uint, int>)&FreeVirtual;

            return (IntPtr)vtbl;
        }
    }

    // =========================================================================
    // ICLRDataTarget3 vtable (ICLRDataTarget2 + 3 methods, slots 16-18)
    // =========================================================================
    private static class ICLRDataTarget3Vtbl
    {
        public static IntPtr Create(IntPtr qi, IntPtr addRef, IntPtr release)
        {
            IntPtr* vtbl = (IntPtr*)RuntimeHelpers.AllocateTypeAssociatedMemory(
                typeof(ICLRDataTarget3Vtbl), IntPtr.Size * 19);

            // ICLRDataTarget base (slots 0-13)
            vtbl[0] = qi;
            vtbl[1] = addRef;
            vtbl[2] = release;
            vtbl[3] = (IntPtr)(delegate* unmanaged<IntPtr, uint*, int>)&GetMachineType;
            vtbl[4] = (IntPtr)(delegate* unmanaged<IntPtr, uint*, int>)&GetPointerSize;
            vtbl[5] = (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, ulong*, int>)&GetImageBase;
            vtbl[6] = (IntPtr)(delegate* unmanaged<IntPtr, ulong, byte*, uint, uint*, int>)&ReadVirtual;
            vtbl[7] = (IntPtr)(delegate* unmanaged<IntPtr, ulong, byte*, uint, uint*, int>)&WriteVirtual;
            vtbl[8] = (IntPtr)(delegate* unmanaged<IntPtr, uint, uint, ulong*, int>)&GetTLSValue;
            vtbl[9] = (IntPtr)(delegate* unmanaged<IntPtr, uint, uint, ulong, int>)&SetTLSValue;
            vtbl[10] = (IntPtr)(delegate* unmanaged<IntPtr, uint*, int>)&GetCurrentThreadID;
            vtbl[11] = (IntPtr)(delegate* unmanaged<IntPtr, uint, uint, int, byte*, int>)&GetThreadContext;
            vtbl[12] = (IntPtr)(delegate* unmanaged<IntPtr, uint, uint, byte*, int>)&SetThreadContext;
            vtbl[13] = (IntPtr)(delegate* unmanaged<IntPtr, uint, uint, byte*, uint, byte*, int>)&Request;
            // ICLRDataTarget2 (slots 14-15)
            vtbl[14] = (IntPtr)(delegate* unmanaged<IntPtr, ulong, uint, uint, uint, ulong*, int>)&AllocVirtual;
            vtbl[15] = (IntPtr)(delegate* unmanaged<IntPtr, ulong, uint, uint, int>)&FreeVirtual;
            // ICLRDataTarget3 (slots 16-18)
            vtbl[16] = (IntPtr)(delegate* unmanaged<IntPtr, uint, uint*, byte*, int>)&GetExceptionRecord;
            vtbl[17] = (IntPtr)(delegate* unmanaged<IntPtr, uint, uint*, byte*, int>)&GetExceptionContextRecord;
            vtbl[18] = (IntPtr)(delegate* unmanaged<IntPtr, uint*, int>)&GetExceptionThreadID;

            return (IntPtr)vtbl;
        }
    }

    // =========================================================================
    // IXCLRDataTarget3 vtable — inherits ICLRDataTarget2 (slots 0-15) + GetMetaData (slot 16)
    // Per xclrdata.idl: interface IXCLRDataTarget3 : ICLRDataTarget2
    // =========================================================================
    private static class IXCLRDataTarget3Vtbl
    {
        public static IntPtr Create(IntPtr qi, IntPtr addRef, IntPtr release)
        {
            IntPtr* vtbl = (IntPtr*)RuntimeHelpers.AllocateTypeAssociatedMemory(
                typeof(IXCLRDataTarget3Vtbl), IntPtr.Size * 17);

            // IUnknown (slots 0-2)
            vtbl[0] = qi;
            vtbl[1] = addRef;
            vtbl[2] = release;
            // ICLRDataTarget (slots 3-13)
            vtbl[3] = (IntPtr)(delegate* unmanaged<IntPtr, uint*, int>)&GetMachineType;
            vtbl[4] = (IntPtr)(delegate* unmanaged<IntPtr, uint*, int>)&GetPointerSize;
            vtbl[5] = (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, ulong*, int>)&GetImageBase;
            vtbl[6] = (IntPtr)(delegate* unmanaged<IntPtr, ulong, byte*, uint, uint*, int>)&ReadVirtual;
            vtbl[7] = (IntPtr)(delegate* unmanaged<IntPtr, ulong, byte*, uint, uint*, int>)&WriteVirtual;
            vtbl[8] = (IntPtr)(delegate* unmanaged<IntPtr, uint, uint, ulong*, int>)&GetTLSValue;
            vtbl[9] = (IntPtr)(delegate* unmanaged<IntPtr, uint, uint, ulong, int>)&SetTLSValue;
            vtbl[10] = (IntPtr)(delegate* unmanaged<IntPtr, uint*, int>)&GetCurrentThreadID;
            vtbl[11] = (IntPtr)(delegate* unmanaged<IntPtr, uint, uint, int, byte*, int>)&GetThreadContext;
            vtbl[12] = (IntPtr)(delegate* unmanaged<IntPtr, uint, uint, byte*, int>)&SetThreadContext;
            vtbl[13] = (IntPtr)(delegate* unmanaged<IntPtr, uint, uint, byte*, uint, byte*, int>)&Request;
            // ICLRDataTarget2 (slots 14-15)
            vtbl[14] = (IntPtr)(delegate* unmanaged<IntPtr, ulong, uint, uint, uint, ulong*, int>)&AllocVirtual;
            vtbl[15] = (IntPtr)(delegate* unmanaged<IntPtr, ulong, uint, uint, int>)&FreeVirtual;
            // IXCLRDataTarget3 (slot 16)
            vtbl[16] = (IntPtr)(delegate* unmanaged<IntPtr, IntPtr, uint, uint, IntPtr, uint, uint, uint, byte*, uint*, int>)&GetMetaData;

            return (IntPtr)vtbl;
        }
    }

    // =========================================================================
    // Shared [UnmanagedCallersOnly] callbacks for all vtables
    // =========================================================================

    [UnmanagedCallersOnly]
    private static int GetMachineType(IntPtr self, uint* pMachine)
    {
        try
        {
            if (DataTarget.EnableTracing) Console.Error.WriteLine("[DAC] GetMachineType");
            DataTarget target = ComInterfaceDispatch.GetInstance<DataTarget>((ComInterfaceDispatch*)self);
            *pMachine = target.GetMachineType();
            return *pMachine != 0 ? HResult.S_OK : HResult.E_FAIL;
        }
        catch
        {
            return HResult.E_FAIL;
        }
    }

    [UnmanagedCallersOnly]
    private static int GetPointerSize(IntPtr self, uint* pSize)
    {
        try
        {
            if (DataTarget.EnableTracing) Console.Error.WriteLine("[DAC] GetPointerSize");
            DataTarget target = ComInterfaceDispatch.GetInstance<DataTarget>((ComInterfaceDispatch*)self);
            *pSize = (uint)target.GetPointerSize();
            return (*pSize == 4 || *pSize == 8) ? HResult.S_OK : HResult.E_FAIL;
        }
        catch
        {
            return HResult.E_FAIL;
        }
    }

    [UnmanagedCallersOnly]
    private static int GetImageBase(IntPtr self, IntPtr imagePathPtr, ulong* pBaseAddress)
    {
        try
        {
            DataTarget target = ComInterfaceDispatch.GetInstance<DataTarget>((ComInterfaceDispatch*)self);
            string? imagePath = Marshal.PtrToStringUni(imagePathPtr);
            if (DataTarget.EnableTracing) Console.Error.WriteLine($"[DAC] GetImageBase: {imagePath}");
            if (imagePath is null)
                return HResult.E_INVALIDARG;

            *pBaseAddress = target.GetImageBase(imagePath);
            return *pBaseAddress != 0 ? HResult.S_OK : HResult.E_FAIL;
        }
        catch
        {
            return HResult.E_FAIL;
        }
    }

    [UnmanagedCallersOnly]
    private static int ReadVirtual(IntPtr self, ulong address, byte* buffer, uint bytesRequested, uint* pBytesRead)
    {
        try
        {
            if (DataTarget.EnableTracing) Console.Error.WriteLine($"[DAC] ReadVirtual: addr=0x{address:X} size={bytesRequested}");
            DataTarget target = ComInterfaceDispatch.GetInstance<DataTarget>((ComInterfaceDispatch*)self);
            Span<byte> span = new(buffer, (int)bytesRequested);
            bool ok = target.ReadVirtual(address, span, out int bytesRead);
            if (pBytesRead != null)
                *pBytesRead = (uint)bytesRead;
            return ok ? HResult.S_OK : HResult.E_FAIL;
        }
        catch
        {
            return HResult.E_FAIL;
        }
    }

    [UnmanagedCallersOnly]
    private static int WriteVirtual(IntPtr self, ulong address, byte* buffer, uint bytesRequested, uint* pBytesWritten)
    {
        // Read-only dump — pretend success
        if (pBytesWritten != null)
            *pBytesWritten = bytesRequested;
        return HResult.S_OK;
    }

    [UnmanagedCallersOnly]
    private static int GetTLSValue(IntPtr self, uint threadID, uint index, ulong* pValue)
    {
        *pValue = 0;
        return HResult.E_NOTIMPL;
    }

    [UnmanagedCallersOnly]
    private static int SetTLSValue(IntPtr self, uint threadID, uint index, ulong value)
    {
        return HResult.E_NOTIMPL;
    }

    [UnmanagedCallersOnly]
    private static int GetCurrentThreadID(IntPtr self, uint* pThreadID)
    {
        try
        {
            DataTarget target = ComInterfaceDispatch.GetInstance<DataTarget>((ComInterfaceDispatch*)self);
            if (target.CoreDump.Threads.Count > 0)
            {
                *pThreadID = target.CoreDump.Threads[0].ThreadId;
                return HResult.S_OK;
            }

            *pThreadID = 0;
            return HResult.E_FAIL;
        }
        catch
        {
            return HResult.E_FAIL;
        }
    }

    [UnmanagedCallersOnly]
    private static int GetThreadContext(IntPtr self, uint threadID, uint contextFlags, int contextSize, byte* context)
    {
        try
        {
            if (DataTarget.EnableTracing) Console.Error.WriteLine($"[DAC] GetThreadContext: tid={threadID} flags=0x{contextFlags:X} size={contextSize}");
            DataTarget target = ComInterfaceDispatch.GetInstance<DataTarget>((ComInterfaceDispatch*)self);
            Span<byte> span = new(context, contextSize);
            return target.GetThreadContext(threadID, contextFlags, span) ? HResult.S_OK : HResult.E_FAIL;
        }
        catch
        {
            return HResult.E_FAIL;
        }
    }

    [UnmanagedCallersOnly]
    private static int SetThreadContext(IntPtr self, uint threadID, uint contextSize, byte* context)
    {
        return HResult.E_NOTIMPL;
    }

    [UnmanagedCallersOnly]
    private static int Request(IntPtr self, uint reqCode, uint inBufferSize, byte* inBuffer, uint outBufferSize, byte* outBuffer)
    {
        return HResult.E_NOTIMPL;
    }

    // ICLRDataTarget2 methods

    [UnmanagedCallersOnly]
    private static int AllocVirtual(IntPtr self, ulong addr, uint size, uint typeFlags, uint protectFlags, ulong* pVirt)
    {
        // Cannot allocate in a dump
        *pVirt = 0;
        return HResult.E_NOTIMPL;
    }

    [UnmanagedCallersOnly]
    private static int FreeVirtual(IntPtr self, ulong addr, uint size, uint typeFlags)
    {
        return HResult.E_NOTIMPL;
    }

    // ICLRDataTarget3 methods

    [UnmanagedCallersOnly]
    private static int GetExceptionRecord(IntPtr self, uint bufferSize, uint* bufferUsed, byte* buffer)
    {
        // Not available from ELF core dumps in the general case
        if (bufferUsed != null)
            *bufferUsed = 0;
        return HResult.E_NOTIMPL;
    }

    [UnmanagedCallersOnly]
    private static int GetExceptionContextRecord(IntPtr self, uint bufferSize, uint* bufferUsed, byte* buffer)
    {
        if (bufferUsed != null)
            *bufferUsed = 0;
        return HResult.E_NOTIMPL;
    }

    [UnmanagedCallersOnly]
    private static int GetExceptionThreadID(IntPtr self, uint* pThreadID)
    {
        try
        {
            DataTarget target = ComInterfaceDispatch.GetInstance<DataTarget>((ComInterfaceDispatch*)self);
            // The first thread in the core dump is typically the crashing thread
            if (target.CoreDump.Threads.Count > 0)
            {
                *pThreadID = target.CoreDump.Threads[0].ThreadId;
                return HResult.S_OK;
            }

            *pThreadID = 0;
            return HResult.E_FAIL;
        }
        catch
        {
            return HResult.E_FAIL;
        }
    }

    // IXCLRDataTarget3 method

    [UnmanagedCallersOnly]
    private static int GetMetaData(IntPtr self, IntPtr fileNamePtr, uint imageTimestamp, uint imageSize,
                                   IntPtr mvid, uint mdRva, uint flags, uint bufferSize, byte* buffer, uint* pDataSize)
    {
        // Metadata loading from ELF mapped files is not implemented yet.
        // The DAC can fall back to reading metadata from the dump's memory.
        if (pDataSize != null)
            *pDataSize = 0;
        return HResult.E_NOTIMPL;
    }
}
