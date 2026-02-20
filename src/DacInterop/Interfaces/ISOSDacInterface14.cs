using System.Runtime.InteropServices;

namespace DacInterop;

/// <summary>
/// Managed wrapper for the native ISOSDacInterface14 COM interface.
///
/// UUID: 9aa22aca-6dc6-4a0c-b4e0-70d2416b9837
/// Defined in: runtime/src/coreclr/inc/sospriv.idl
/// </summary>
public sealed unsafe class SosDac14 : NativeComObject
{
    public static readonly Guid IID = new("9aa22aca-6dc6-4a0c-b4e0-70d2416b9837");

    public SosDac14(IntPtr pUnknown) : base(pUnknown) { }

    private ref readonly ISOSDacInterface14VTable VT
        => ref *(ISOSDacInterface14VTable*)VTable;

    public HResult GetStaticBaseAddress(ulong methodTable, out ulong nonGCStaticsAddress, out ulong gcStaticsAddress)
    {
        fixed (ulong* pNonGC = &nonGCStaticsAddress)
        fixed (ulong* pGC = &gcStaticsAddress)
            return VT.GetStaticBaseAddress(Self, methodTable, pNonGC, pGC);
    }

    public HResult GetThreadStaticBaseAddress(ulong methodTable, ulong thread, out ulong nonGCStaticsAddress, out ulong gcStaticsAddress)
    {
        fixed (ulong* pNonGC = &nonGCStaticsAddress)
        fixed (ulong* pGC = &gcStaticsAddress)
            return VT.GetThreadStaticBaseAddress(Self, methodTable, thread, pNonGC, pGC);
    }

    public HResult GetMethodTableInitializationFlags(ulong methodTable, out MethodTableInitializationFlags initializationStatus)
    {
        fixed (MethodTableInitializationFlags* p = &initializationStatus)
            return VT.GetMethodTableInitializationFlags(Self, methodTable, p);
    }
}

[StructLayout(LayoutKind.Sequential)]
internal readonly unsafe struct ISOSDacInterface14VTable
{
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, ulong*, ulong*, int> GetStaticBaseAddress;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, ulong, ulong*, ulong*, int> GetThreadStaticBaseAddress;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, MethodTableInitializationFlags*, int> GetMethodTableInitializationFlags;
}
