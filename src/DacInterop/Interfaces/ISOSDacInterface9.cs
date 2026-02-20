using System.Runtime.InteropServices;

namespace DacInterop;

/// <summary>
/// Managed wrapper for the native ISOSDacInterface9 COM interface.
///
/// UUID: 4eca42d8-7e7b-4c8a-a116-7bfbf6929267
/// Defined in: runtime/src/coreclr/inc/sospriv.idl
/// </summary>
public sealed unsafe class SosDac9 : NativeComObject
{
    public static readonly Guid IID = new("4eca42d8-7e7b-4c8a-a116-7bfbf6929267");

    public SosDac9(IntPtr pUnknown) : base(pUnknown) { }

    private ref readonly ISOSDacInterface9VTable VT
        => ref *(ISOSDacInterface9VTable*)VTable;

    public HResult GetBreakingChangeVersion(out int version)
    {
        fixed (int* p = &version)
            return VT.GetBreakingChangeVersion(Self, p);
    }
}

[StructLayout(LayoutKind.Sequential)]
internal readonly unsafe struct ISOSDacInterface9VTable
{
    public readonly delegate* unmanaged[Stdcall]<IntPtr, int*, int> GetBreakingChangeVersion;
}
