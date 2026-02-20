using System.Runtime.InteropServices;

namespace DacInterop;

/// <summary>
/// Managed wrapper for the native ISOSDacInterface13 COM interface.
///
/// UUID: 3176a8ed-597b-4f54-a71f-83695c6a8c5e
/// Defined in: runtime/src/coreclr/inc/sospriv.idl
/// </summary>
public sealed unsafe class SosDac13 : NativeComObject
{
    public static readonly Guid IID = new("3176a8ed-597b-4f54-a71f-83695c6a8c5e");

    public SosDac13(IntPtr pUnknown) : base(pUnknown) { }

    private ref readonly ISOSDacInterface13VTable VT
        => ref *(ISOSDacInterface13VTable*)VTable;

    public HResult TraverseLoaderHeap(ulong loaderHeapAddr, LoaderHeapKind kind, IntPtr callback)
        => VT.TraverseLoaderHeap(Self, loaderHeapAddr, kind, callback);

    public HResult GetDomainLoaderAllocator(ulong domainAddress, out ulong loaderAllocator)
    {
        fixed (ulong* p = &loaderAllocator)
            return VT.GetDomainLoaderAllocator(Self, domainAddress, p);
    }

    public HResult GetLoaderAllocatorHeapNames(int count, IntPtr* ppNames, out int needed)
    {
        fixed (int* pNeeded = &needed)
            return VT.GetLoaderAllocatorHeapNames(Self, count, ppNames, pNeeded);
    }

    public HResult GetLoaderAllocatorHeaps(ulong loaderAllocator, Span<ulong> loaderHeaps, Span<LoaderHeapKind> kinds, out int needed)
    {
        fixed (ulong* pHeaps = loaderHeaps)
        fixed (LoaderHeapKind* pKinds = kinds)
        fixed (int* pNeeded = &needed)
            return VT.GetLoaderAllocatorHeaps(Self, loaderAllocator, loaderHeaps.Length, pHeaps, pKinds, pNeeded);
    }

    public HResult GetHandleTableMemoryRegions(out IntPtr ppEnum)
    {
        fixed (IntPtr* p = &ppEnum)
            return VT.GetHandleTableMemoryRegions(Self, p);
    }

    public HResult GetGCBookkeepingMemoryRegions(out IntPtr ppEnum)
    {
        fixed (IntPtr* p = &ppEnum)
            return VT.GetGCBookkeepingMemoryRegions(Self, p);
    }

    public HResult GetGCFreeRegions(out IntPtr ppEnum)
    {
        fixed (IntPtr* p = &ppEnum)
            return VT.GetGCFreeRegions(Self, p);
    }

    public HResult LockedFlush()
        => VT.LockedFlush(Self);
}

[StructLayout(LayoutKind.Sequential)]
internal readonly unsafe struct ISOSDacInterface13VTable
{
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, LoaderHeapKind, IntPtr, int> TraverseLoaderHeap;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, ulong*, int> GetDomainLoaderAllocator;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, int, IntPtr*, int*, int> GetLoaderAllocatorHeapNames;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, int, ulong*, LoaderHeapKind*, int*, int> GetLoaderAllocatorHeaps;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int> GetHandleTableMemoryRegions;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int> GetGCBookkeepingMemoryRegions;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int> GetGCFreeRegions;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, int> LockedFlush;
}
