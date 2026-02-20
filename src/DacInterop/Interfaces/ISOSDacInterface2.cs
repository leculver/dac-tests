using System.Runtime.InteropServices;

namespace DacInterop;

/// <summary>
/// Managed wrapper for the native ISOSDacInterface2 COM interface.
///
/// UUID: A16026EC-96F4-40BA-87FB-5575986FB7AF
/// Defined in: runtime/src/coreclr/inc/sospriv.idl
/// </summary>
public sealed unsafe class SosDac2 : NativeComObject
{
    public static readonly Guid IID = new("A16026EC-96F4-40BA-87FB-5575986FB7AF");

    public SosDac2(IntPtr pUnknown) : base(pUnknown) { }

    private ref readonly ISOSDacInterface2VTable VT
        => ref *(ISOSDacInterface2VTable*)VTable;

    public HResult GetObjectExceptionData(ulong objAddr, out DacpExceptionObjectData data)
    {
        fixed (DacpExceptionObjectData* p = &data)
            return VT.GetObjectExceptionData(Self, objAddr, p);
    }

    public HResult IsRCWDCOMProxy(ulong rcwAddr, out int isDCOMProxy)
    {
        fixed (int* p = &isDCOMProxy)
            return VT.IsRCWDCOMProxy(Self, rcwAddr, p);
    }
}

[StructLayout(LayoutKind.Sequential)]
internal readonly unsafe struct ISOSDacInterface2VTable
{
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, DacpExceptionObjectData*, int> GetObjectExceptionData;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, int*, int> IsRCWDCOMProxy;
}
