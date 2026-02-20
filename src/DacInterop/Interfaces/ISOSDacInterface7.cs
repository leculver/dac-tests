using System.Runtime.InteropServices;

namespace DacInterop;

/// <summary>
/// Managed wrapper for the native ISOSDacInterface7 COM interface.
///
/// UUID: c1020dde-fe98-4536-a53b-f35a74c327eb
/// Defined in: runtime/src/coreclr/inc/sospriv.idl
/// </summary>
public sealed unsafe class SosDac7 : NativeComObject
{
    public static readonly Guid IID = new("c1020dde-fe98-4536-a53b-f35a74c327eb");

    public SosDac7(IntPtr pUnknown) : base(pUnknown) { }

    private ref readonly ISOSDacInterface7VTable VT
        => ref *(ISOSDacInterface7VTable*)VTable;

    public HResult GetPendingReJITID(ulong methodDesc, out int rejitId)
    {
        fixed (int* p = &rejitId)
            return VT.GetPendingReJITID(Self, methodDesc, p);
    }

    public HResult GetReJITInformation(ulong methodDesc, int rejitId, out DacpReJitData2 rejitData)
    {
        fixed (DacpReJitData2* p = &rejitData)
            return VT.GetReJITInformation(Self, methodDesc, rejitId, p);
    }

    public HResult GetProfilerModifiedILInformation(ulong methodDesc, out DacpProfilerILData ilData)
    {
        fixed (DacpProfilerILData* p = &ilData)
            return VT.GetProfilerModifiedILInformation(Self, methodDesc, p);
    }

    public HResult GetMethodsWithProfilerModifiedIL(ulong module, Span<ulong> methodDescs, out int needed)
    {
        fixed (ulong* p = methodDescs)
        fixed (int* pNeeded = &needed)
            return VT.GetMethodsWithProfilerModifiedIL(Self, module, p, methodDescs.Length, pNeeded);
    }
}

[StructLayout(LayoutKind.Sequential)]
internal readonly unsafe struct ISOSDacInterface7VTable
{
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, int*, int> GetPendingReJITID;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, int, DacpReJitData2*, int> GetReJITInformation;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, DacpProfilerILData*, int> GetProfilerModifiedILInformation;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, ulong*, int, int*, int> GetMethodsWithProfilerModifiedIL;
}
