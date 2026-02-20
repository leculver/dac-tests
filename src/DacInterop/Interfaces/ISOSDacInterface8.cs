using System.Runtime.InteropServices;

namespace DacInterop;

/// <summary>
/// Managed wrapper for the native ISOSDacInterface8 COM interface.
///
/// UUID: c12f35a9-e55c-4520-a894-b3dc5165dfce
/// Defined in: runtime/src/coreclr/inc/sospriv.idl
/// </summary>
public sealed unsafe class SosDac8 : NativeComObject
{
    public static readonly Guid IID = new("c12f35a9-e55c-4520-a894-b3dc5165dfce");

    public SosDac8(IntPtr pUnknown) : base(pUnknown) { }

    private ref readonly ISOSDacInterface8VTable VT
        => ref *(ISOSDacInterface8VTable*)VTable;

    public HResult GetNumberGenerations(out uint generations)
    {
        fixed (uint* p = &generations)
            return VT.GetNumberGenerations(Self, p);
    }

    public HResult GetGenerationTable(Span<DacpGenerationData> data, out uint needed)
    {
        fixed (DacpGenerationData* p = data)
        fixed (uint* pNeeded = &needed)
            return VT.GetGenerationTable(Self, (uint)data.Length, p, pNeeded);
    }

    public HResult GetFinalizationFillPointers(Span<ulong> pointers, out uint needed)
    {
        fixed (ulong* p = pointers)
        fixed (uint* pNeeded = &needed)
            return VT.GetFinalizationFillPointers(Self, (uint)pointers.Length, p, pNeeded);
    }

    public HResult GetGenerationTableSvr(ulong heapAddr, Span<DacpGenerationData> data, out uint needed)
    {
        fixed (DacpGenerationData* p = data)
        fixed (uint* pNeeded = &needed)
            return VT.GetGenerationTableSvr(Self, heapAddr, (uint)data.Length, p, pNeeded);
    }

    public HResult GetFinalizationFillPointersSvr(ulong heapAddr, Span<ulong> pointers, out uint needed)
    {
        fixed (ulong* p = pointers)
        fixed (uint* pNeeded = &needed)
            return VT.GetFinalizationFillPointersSvr(Self, heapAddr, (uint)pointers.Length, p, pNeeded);
    }

    public HResult GetAssemblyLoadContext(ulong methodTable, out ulong assemblyLoadContext)
    {
        fixed (ulong* p = &assemblyLoadContext)
            return VT.GetAssemblyLoadContext(Self, methodTable, p);
    }
}

[StructLayout(LayoutKind.Sequential)]
internal readonly unsafe struct ISOSDacInterface8VTable
{
    public readonly delegate* unmanaged[Stdcall]<IntPtr, uint*, int> GetNumberGenerations;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, uint, DacpGenerationData*, uint*, int> GetGenerationTable;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, uint, ulong*, uint*, int> GetFinalizationFillPointers;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, uint, DacpGenerationData*, uint*, int> GetGenerationTableSvr;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, uint, ulong*, uint*, int> GetFinalizationFillPointersSvr;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, ulong*, int> GetAssemblyLoadContext;
}
