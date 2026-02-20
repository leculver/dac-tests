using System.Runtime.InteropServices;

namespace DacInterop;

/// <summary>
/// Managed wrapper for the native ISOSDacInterface12 COM interface.
///
/// UUID: 1b93bacc-8ca4-432d-943a-3e6e7ec0b0a3
/// Defined in: runtime/src/coreclr/inc/sospriv.idl
/// </summary>
public sealed unsafe class SosDac12 : NativeComObject
{
    public static readonly Guid IID = new("1b93bacc-8ca4-432d-943a-3e6e7ec0b0a3");

    public SosDac12(IntPtr pUnknown) : base(pUnknown) { }

    private ref readonly ISOSDacInterface12VTable VT
        => ref *(ISOSDacInterface12VTable*)VTable;

    public HResult GetGlobalAllocationContext(out ulong allocPtr, out ulong allocLimit)
    {
        fixed (ulong* pPtr = &allocPtr)
        fixed (ulong* pLimit = &allocLimit)
            return VT.GetGlobalAllocationContext(Self, pPtr, pLimit);
    }
}

[StructLayout(LayoutKind.Sequential)]
internal readonly unsafe struct ISOSDacInterface12VTable
{
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong*, ulong*, int> GetGlobalAllocationContext;
}
