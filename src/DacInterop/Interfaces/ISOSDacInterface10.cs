using System.Runtime.InteropServices;

namespace DacInterop;

/// <summary>
/// Managed wrapper for the native ISOSDacInterface10 COM interface.
///
/// UUID: 90B8FCC3-7251-4B0A-AE3D-5C13A67EC9AA
/// Defined in: runtime/src/coreclr/inc/sospriv.idl
/// </summary>
public sealed unsafe class SosDac10 : NativeComObject
{
    public static readonly Guid IID = new("90B8FCC3-7251-4B0A-AE3D-5C13A67EC9AA");

    public SosDac10(IntPtr pUnknown) : base(pUnknown) { }

    private ref readonly ISOSDacInterface10VTable VT
        => ref *(ISOSDacInterface10VTable*)VTable;

    public HResult GetObjectComWrappersData(ulong objAddr, out ulong rcw, Span<ulong> mowList, out uint needed)
    {
        fixed (ulong* pRcw = &rcw)
        fixed (ulong* pMow = mowList)
        fixed (uint* pNeeded = &needed)
            return VT.GetObjectComWrappersData(Self, objAddr, pRcw, (uint)mowList.Length, pMow, pNeeded);
    }

    public HResult IsComWrappersCCW(ulong ccw, out int isComWrappersCCW)
    {
        fixed (int* p = &isComWrappersCCW)
            return VT.IsComWrappersCCW(Self, ccw, p);
    }

    public HResult GetComWrappersCCWData(ulong ccw, out ulong managedObject, out int refCount)
    {
        fixed (ulong* pObj = &managedObject)
        fixed (int* pRef = &refCount)
            return VT.GetComWrappersCCWData(Self, ccw, pObj, pRef);
    }

    public HResult IsComWrappersRCW(ulong rcw, out int isComWrappersRCW)
    {
        fixed (int* p = &isComWrappersRCW)
            return VT.IsComWrappersRCW(Self, rcw, p);
    }

    public HResult GetComWrappersRCWData(ulong rcw, out ulong identity)
    {
        fixed (ulong* p = &identity)
            return VT.GetComWrappersRCWData(Self, rcw, p);
    }
}

[StructLayout(LayoutKind.Sequential)]
internal readonly unsafe struct ISOSDacInterface10VTable
{
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, ulong*, uint, ulong*, uint*, int> GetObjectComWrappersData;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, int*, int> IsComWrappersCCW;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, ulong*, int*, int> GetComWrappersCCWData;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, int*, int> IsComWrappersRCW;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, ulong*, int> GetComWrappersRCWData;
}
