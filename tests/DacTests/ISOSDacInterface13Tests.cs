using System.Runtime.InteropServices;
using DacInterop;
using Xunit;
using Xunit.Abstractions;

namespace DacTests;

/// <summary>
/// Systematic tests for ISOSDacInterface13:
///   TraverseLoaderHeap(CLRDATA_ADDRESS loaderHeapAddr, LoaderHeapKind kind, VISITHEAP pCallback)
///   GetDomainLoaderAllocator(CLRDATA_ADDRESS domainAddress, CLRDATA_ADDRESS* pLoaderAllocator)
///   GetLoaderAllocatorHeapNames(int count, const char** ppNames, int* pNeeded)
///   GetLoaderAllocatorHeaps(CLRDATA_ADDRESS loaderAllocator, int count, CLRDATA_ADDRESS* pLoaderHeaps, LoaderHeapKind* pKinds, int* pNeeded)
///   GetHandleTableMemoryRegions(ISOSMemoryEnum** ppEnum)
///   GetGCBookkeepingMemoryRegions(ISOSMemoryEnum** ppEnum)
///   GetGCFreeRegions(ISOSMemoryEnum** ppEnum)
///   LockedFlush()
///
/// UUID: 3176a8ed-597b-4f54-a71f-83695c6a8c5e
/// Defined in: runtime/src/coreclr/inc/sospriv.idl
///
/// TraverseLoaderHeap is the ISOSDacInterface13 overload that adds a LoaderHeapKind parameter.
/// The memory enum methods return ISOSMemoryEnum COM objects (ISOSEnum : IUnknown + Next).
/// </summary>
public class ISOSDacInterface13Tests : DacTestBase
{
    private const ulong GarbageAddr = 0xDEAD_BEEF_CAFE_BABEul;

    public ISOSDacInterface13Tests(DacTestFixture fixture, ITestOutputHelper output)
        : base(fixture, output) { }

    // ====================================================================
    // Helpers
    // ====================================================================

    private SosDac13? GetSosDac13()
    {
        IntPtr ptr = Fixture.Dac.QueryInterface(SosDac13.IID);
        return ptr != IntPtr.Zero ? new SosDac13(ptr) : null;
    }

    /// <summary>Gets the first AppDomain address from the store.</summary>
    private ulong GetValidDomainAddress()
    {
        HResult hr = Fixture.SosDac.GetAppDomainStoreData(out var store);
        if (!hr.Succeeded || store.DomainCount == 0) return 0;

        ulong[] domains = new ulong[store.DomainCount];
        hr = Fixture.SosDac.GetAppDomainList(domains, out uint count);
        if (!hr.Succeeded || count == 0) return 0;
        return domains[0];
    }

    /// <summary>
    /// Safely releases a COM interface pointer returned by the DAC (e.g., ISOSMemoryEnum*).
    /// </summary>
    private static unsafe void SafeRelease(IntPtr pUnk)
    {
        if (pUnk == IntPtr.Zero) return;
        // Call IUnknown::Release — slot 2 in the vtable
        var vtbl = *(void***)pUnk;
        ((delegate* unmanaged[Stdcall]<IntPtr, int>)vtbl[2])(pUnk);
    }

    /// <summary>
    /// Calls ISOSEnum::GetCount on a returned enum pointer (vtable slot 5 = QI+AddRef+Release+Skip+Reset+GetCount).
    /// </summary>
    private static unsafe HResult GetEnumCount(IntPtr pEnum, out uint count)
    {
        count = 0;
        if (pEnum == IntPtr.Zero) return new HResult(HResult.E_POINTER);
        var vtbl = *(void***)pEnum;
        // ISOSEnum::GetCount is slot 5 (0-indexed): QI(0), AddRef(1), Release(2), Skip(3), Reset(4), GetCount(5)
        fixed (uint* pCount = &count)
            return new HResult(((delegate* unmanaged[Stdcall]<IntPtr, uint*, int>)vtbl[5])(pEnum, pCount));
    }

    // ====================================================================
    // Interface availability
    // ====================================================================

    [Fact]
    public void ISOSDacInterface13_CanBeQueried()
    {
        if (SkipIfUnavailable()) return;
        using var dac13 = GetSosDac13();
        Output?.WriteLine(dac13 is not null
            ? "ISOSDacInterface13 is available"
            : "ISOSDacInterface13 is NOT available (QI returned E_NOINTERFACE)");
    }

    // ====================================================================
    // TraverseLoaderHeap — with LoaderHeapKind overload
    // ====================================================================

    [Fact]
    public void TraverseLoaderHeap_Zero_Normal_NullCallback()
    {
        if (SkipIfUnavailable()) return;
        using var dac13 = GetSosDac13();
        if (dac13 is null) { Output?.WriteLine("ISOSDacInterface13 not supported — skipping"); return; }

        HResult hr = dac13.TraverseLoaderHeap(0, LoaderHeapKind.Normal, IntPtr.Zero);
        Output?.WriteLine($"TraverseLoaderHeap(0, Normal, null): hr={hr}");
    }

    [Fact]
    public void TraverseLoaderHeap_Zero_ExplicitControl_NullCallback()
    {
        if (SkipIfUnavailable()) return;
        using var dac13 = GetSosDac13();
        if (dac13 is null) { Output?.WriteLine("ISOSDacInterface13 not supported — skipping"); return; }

        HResult hr = dac13.TraverseLoaderHeap(0, LoaderHeapKind.ExplicitControl, IntPtr.Zero);
        Output?.WriteLine($"TraverseLoaderHeap(0, ExplicitControl, null): hr={hr}");
    }

    [Fact]
    public void TraverseLoaderHeap_Garbage_Normal_NullCallback()
    {
        if (SkipIfUnavailable()) return;
        using var dac13 = GetSosDac13();
        if (dac13 is null) { Output?.WriteLine("ISOSDacInterface13 not supported — skipping"); return; }

        HResult hr = dac13.TraverseLoaderHeap(GarbageAddr, LoaderHeapKind.Normal, IntPtr.Zero);
        Output?.WriteLine($"TraverseLoaderHeap(garbage, Normal, null): hr={hr}");
    }

    [Fact]
    public void TraverseLoaderHeap_Garbage_ExplicitControl_NullCallback()
    {
        if (SkipIfUnavailable()) return;
        using var dac13 = GetSosDac13();
        if (dac13 is null) { Output?.WriteLine("ISOSDacInterface13 not supported — skipping"); return; }

        HResult hr = dac13.TraverseLoaderHeap(GarbageAddr, LoaderHeapKind.ExplicitControl, IntPtr.Zero);
        Output?.WriteLine($"TraverseLoaderHeap(garbage, ExplicitControl, null): hr={hr}");
    }

    [Fact]
    public void TraverseLoaderHeap_MaxAddr_Normal_NullCallback()
    {
        if (SkipIfUnavailable()) return;
        using var dac13 = GetSosDac13();
        if (dac13 is null) { Output?.WriteLine("ISOSDacInterface13 not supported — skipping"); return; }

        HResult hr = dac13.TraverseLoaderHeap(ulong.MaxValue, LoaderHeapKind.Normal, IntPtr.Zero);
        Output?.WriteLine($"TraverseLoaderHeap(MaxValue, Normal, null): hr={hr}");
    }

    [Fact]
    public void TraverseLoaderHeap_InvalidKind_NullCallback()
    {
        if (SkipIfUnavailable()) return;
        using var dac13 = GetSosDac13();
        if (dac13 is null) { Output?.WriteLine("ISOSDacInterface13 not supported — skipping"); return; }

        // Pass an invalid LoaderHeapKind value (99)
        HResult hr = dac13.TraverseLoaderHeap(0, (LoaderHeapKind)99, IntPtr.Zero);
        Output?.WriteLine($"TraverseLoaderHeap(0, kind=99, null): hr={hr}");
    }

    // ====================================================================
    // GetDomainLoaderAllocator
    // ====================================================================

    [Fact]
    public void GetDomainLoaderAllocator_Zero()
    {
        if (SkipIfUnavailable()) return;
        using var dac13 = GetSosDac13();
        if (dac13 is null) { Output?.WriteLine("ISOSDacInterface13 not supported — skipping"); return; }

        HResult hr = dac13.GetDomainLoaderAllocator(0, out ulong loaderAlloc);
        Output?.WriteLine($"GetDomainLoaderAllocator(0): hr={hr}, loaderAlloc=0x{loaderAlloc:X}");
    }

    [Fact]
    public void GetDomainLoaderAllocator_Garbage()
    {
        if (SkipIfUnavailable()) return;
        using var dac13 = GetSosDac13();
        if (dac13 is null) { Output?.WriteLine("ISOSDacInterface13 not supported — skipping"); return; }

        HResult hr = dac13.GetDomainLoaderAllocator(GarbageAddr, out ulong loaderAlloc);
        Output?.WriteLine($"GetDomainLoaderAllocator(garbage=0x{GarbageAddr:X}): hr={hr}, loaderAlloc=0x{loaderAlloc:X}");
    }

    [Fact]
    public void GetDomainLoaderAllocator_MaxAddr()
    {
        if (SkipIfUnavailable()) return;
        using var dac13 = GetSosDac13();
        if (dac13 is null) { Output?.WriteLine("ISOSDacInterface13 not supported — skipping"); return; }

        HResult hr = dac13.GetDomainLoaderAllocator(ulong.MaxValue, out ulong loaderAlloc);
        Output?.WriteLine($"GetDomainLoaderAllocator(MaxValue): hr={hr}, loaderAlloc=0x{loaderAlloc:X}");
    }

    [Fact]
    public void GetDomainLoaderAllocator_SmallAddr()
    {
        if (SkipIfUnavailable()) return;
        using var dac13 = GetSosDac13();
        if (dac13 is null) { Output?.WriteLine("ISOSDacInterface13 not supported — skipping"); return; }

        HResult hr = dac13.GetDomainLoaderAllocator(0x1000, out ulong loaderAlloc);
        Output?.WriteLine($"GetDomainLoaderAllocator(0x1000): hr={hr}, loaderAlloc=0x{loaderAlloc:X}");
    }

    [Fact]
    public void GetDomainLoaderAllocator_ValidDomain()
    {
        if (SkipIfUnavailable()) return;
        using var dac13 = GetSosDac13();
        if (dac13 is null) { Output?.WriteLine("ISOSDacInterface13 not supported — skipping"); return; }

        ulong domain = GetValidDomainAddress();
        if (domain == 0) { Output?.WriteLine("No valid domain address found — skipping"); return; }

        HResult hr = dac13.GetDomainLoaderAllocator(domain, out ulong loaderAlloc);
        Output?.WriteLine($"GetDomainLoaderAllocator(domain=0x{domain:X}): hr={hr}, loaderAlloc=0x{loaderAlloc:X}");

        if (hr.Succeeded)
        {
            Assert.NotEqual(0UL, loaderAlloc);
            Output?.WriteLine($"Loader allocator for domain: 0x{loaderAlloc:X}");
        }
    }

    // ====================================================================
    // GetLoaderAllocatorHeapNames
    // ====================================================================

    [Fact]
    public unsafe void GetLoaderAllocatorHeapNames_QueryCount()
    {
        if (SkipIfUnavailable()) return;
        using var dac13 = GetSosDac13();
        if (dac13 is null) { Output?.WriteLine("ISOSDacInterface13 not supported — skipping"); return; }

        // Pass count=0 to query how many heap names exist
        HResult hr = dac13.GetLoaderAllocatorHeapNames(0, null, out int needed);
        Output?.WriteLine($"GetLoaderAllocatorHeapNames(0, null): hr={hr}, needed={needed}");

        if (hr.Succeeded || hr.Value == HResult.S_FALSE)
        {
            Output?.WriteLine($"There are {needed} loader allocator heap names");
        }
    }

    [Fact]
    public unsafe void GetLoaderAllocatorHeapNames_RetrieveNames()
    {
        if (SkipIfUnavailable()) return;
        using var dac13 = GetSosDac13();
        if (dac13 is null) { Output?.WriteLine("ISOSDacInterface13 not supported — skipping"); return; }

        // First query count
        HResult hr = dac13.GetLoaderAllocatorHeapNames(0, null, out int needed);
        if ((!hr.Succeeded && hr.Value != HResult.S_FALSE) || needed == 0)
        {
            Output?.WriteLine($"GetLoaderAllocatorHeapNames count query: hr={hr}, needed={needed} — skipping");
            return;
        }

        Output?.WriteLine($"Heap name count: {needed}");

        // Allocate array of IntPtr for the const char* pointers
        IntPtr* ppNames = stackalloc IntPtr[needed];
        hr = dac13.GetLoaderAllocatorHeapNames(needed, ppNames, out int actualNeeded);
        Output?.WriteLine($"GetLoaderAllocatorHeapNames({needed}): hr={hr}, actualNeeded={actualNeeded}");

        if (hr.Succeeded)
        {
            for (int i = 0; i < Math.Min(actualNeeded, needed); i++)
            {
                string? name = ppNames[i] != IntPtr.Zero ? Marshal.PtrToStringAnsi(ppNames[i]) : "(null)";
                Output?.WriteLine($"  Heap[{i}]: {name}");
            }
        }
    }

    // ====================================================================
    // GetLoaderAllocatorHeaps
    // ====================================================================

    [Fact]
    public void GetLoaderAllocatorHeaps_Zero()
    {
        if (SkipIfUnavailable()) return;
        using var dac13 = GetSosDac13();
        if (dac13 is null) { Output?.WriteLine("ISOSDacInterface13 not supported — skipping"); return; }

        HResult hr = dac13.GetLoaderAllocatorHeaps(0, Span<ulong>.Empty, Span<LoaderHeapKind>.Empty, out int needed);
        Output?.WriteLine($"GetLoaderAllocatorHeaps(0, empty): hr={hr}, needed={needed}");
    }

    [Fact]
    public void GetLoaderAllocatorHeaps_Garbage()
    {
        if (SkipIfUnavailable()) return;
        using var dac13 = GetSosDac13();
        if (dac13 is null) { Output?.WriteLine("ISOSDacInterface13 not supported — skipping"); return; }

        HResult hr = dac13.GetLoaderAllocatorHeaps(GarbageAddr, Span<ulong>.Empty, Span<LoaderHeapKind>.Empty, out int needed);
        Output?.WriteLine($"GetLoaderAllocatorHeaps(garbage): hr={hr}, needed={needed}");
    }

    [Fact]
    public void GetLoaderAllocatorHeaps_MaxAddr()
    {
        if (SkipIfUnavailable()) return;
        using var dac13 = GetSosDac13();
        if (dac13 is null) { Output?.WriteLine("ISOSDacInterface13 not supported — skipping"); return; }

        HResult hr = dac13.GetLoaderAllocatorHeaps(ulong.MaxValue, Span<ulong>.Empty, Span<LoaderHeapKind>.Empty, out int needed);
        Output?.WriteLine($"GetLoaderAllocatorHeaps(MaxValue): hr={hr}, needed={needed}");
    }

    [Fact]
    public void GetLoaderAllocatorHeaps_ValidLoaderAllocator()
    {
        if (SkipIfUnavailable()) return;
        using var dac13 = GetSosDac13();
        if (dac13 is null) { Output?.WriteLine("ISOSDacInterface13 not supported — skipping"); return; }

        // Get a valid loader allocator via GetDomainLoaderAllocator
        ulong domain = GetValidDomainAddress();
        if (domain == 0) { Output?.WriteLine("No valid domain — skipping"); return; }

        HResult hrLA = dac13.GetDomainLoaderAllocator(domain, out ulong loaderAlloc);
        if (!hrLA.Succeeded || loaderAlloc == 0)
        {
            Output?.WriteLine($"GetDomainLoaderAllocator(0x{domain:X}): hr={hrLA}, loaderAlloc=0x{loaderAlloc:X} — skipping");
            return;
        }

        Output?.WriteLine($"Using loader allocator 0x{loaderAlloc:X}");

        // First query count
        HResult hr = dac13.GetLoaderAllocatorHeaps(loaderAlloc, Span<ulong>.Empty, Span<LoaderHeapKind>.Empty, out int needed);
        Output?.WriteLine($"GetLoaderAllocatorHeaps(0x{loaderAlloc:X}, count query): hr={hr}, needed={needed}");

        if ((!hr.Succeeded && hr.Value != HResult.S_FALSE) || needed <= 0)
        {
            Output?.WriteLine("Cannot query heap count — done");
            return;
        }

        // Now retrieve
        ulong[] heaps = new ulong[needed];
        LoaderHeapKind[] kinds = new LoaderHeapKind[needed];
        hr = dac13.GetLoaderAllocatorHeaps(loaderAlloc, heaps, kinds, out int actualNeeded);
        Output?.WriteLine($"GetLoaderAllocatorHeaps(0x{loaderAlloc:X}, {needed}): hr={hr}, actualNeeded={actualNeeded}");

        if (hr.Succeeded)
        {
            for (int i = 0; i < Math.Min(actualNeeded, needed); i++)
            {
                Output?.WriteLine($"  Heap[{i}]: addr=0x{heaps[i]:X}, kind={kinds[i]}");
            }
        }
    }

    // ====================================================================
    // GetHandleTableMemoryRegions
    // ====================================================================

    [Fact]
    public void GetHandleTableMemoryRegions_ReturnsEnum()
    {
        if (SkipIfUnavailable()) return;
        using var dac13 = GetSosDac13();
        if (dac13 is null) { Output?.WriteLine("ISOSDacInterface13 not supported — skipping"); return; }

        HResult hr = dac13.GetHandleTableMemoryRegions(out IntPtr ppEnum);
        Output?.WriteLine($"GetHandleTableMemoryRegions: hr={hr}, ppEnum=0x{ppEnum:X}");

        if (hr.Succeeded && ppEnum != IntPtr.Zero)
        {
            try
            {
                HResult hrCount = GetEnumCount(ppEnum, out uint count);
                Output?.WriteLine($"  ISOSMemoryEnum::GetCount: hr={hrCount}, count={count}");
            }
            finally
            {
                SafeRelease(ppEnum);
            }
        }
    }

    [Fact]
    public void GetHandleTableMemoryRegions_CalledTwice()
    {
        if (SkipIfUnavailable()) return;
        using var dac13 = GetSosDac13();
        if (dac13 is null) { Output?.WriteLine("ISOSDacInterface13 not supported — skipping"); return; }

        // Call twice to ensure no resource leak or state corruption
        HResult hr1 = dac13.GetHandleTableMemoryRegions(out IntPtr pEnum1);
        Output?.WriteLine($"GetHandleTableMemoryRegions (1st): hr={hr1}, pEnum=0x{pEnum1:X}");
        if (hr1.Succeeded && pEnum1 != IntPtr.Zero) SafeRelease(pEnum1);

        HResult hr2 = dac13.GetHandleTableMemoryRegions(out IntPtr pEnum2);
        Output?.WriteLine($"GetHandleTableMemoryRegions (2nd): hr={hr2}, pEnum=0x{pEnum2:X}");
        if (hr2.Succeeded && pEnum2 != IntPtr.Zero) SafeRelease(pEnum2);
    }

    // ====================================================================
    // GetGCBookkeepingMemoryRegions
    // ====================================================================

    [Fact]
    public void GetGCBookkeepingMemoryRegions_ReturnsEnum()
    {
        if (SkipIfUnavailable()) return;
        using var dac13 = GetSosDac13();
        if (dac13 is null) { Output?.WriteLine("ISOSDacInterface13 not supported — skipping"); return; }

        HResult hr = dac13.GetGCBookkeepingMemoryRegions(out IntPtr ppEnum);
        Output?.WriteLine($"GetGCBookkeepingMemoryRegions: hr={hr}, ppEnum=0x{ppEnum:X}");

        if (hr.Succeeded && ppEnum != IntPtr.Zero)
        {
            try
            {
                HResult hrCount = GetEnumCount(ppEnum, out uint count);
                Output?.WriteLine($"  ISOSMemoryEnum::GetCount: hr={hrCount}, count={count}");
            }
            finally
            {
                SafeRelease(ppEnum);
            }
        }
    }

    [Fact]
    public void GetGCBookkeepingMemoryRegions_CalledTwice()
    {
        if (SkipIfUnavailable()) return;
        using var dac13 = GetSosDac13();
        if (dac13 is null) { Output?.WriteLine("ISOSDacInterface13 not supported — skipping"); return; }

        HResult hr1 = dac13.GetGCBookkeepingMemoryRegions(out IntPtr pEnum1);
        Output?.WriteLine($"GetGCBookkeepingMemoryRegions (1st): hr={hr1}");
        if (hr1.Succeeded && pEnum1 != IntPtr.Zero) SafeRelease(pEnum1);

        HResult hr2 = dac13.GetGCBookkeepingMemoryRegions(out IntPtr pEnum2);
        Output?.WriteLine($"GetGCBookkeepingMemoryRegions (2nd): hr={hr2}");
        if (hr2.Succeeded && pEnum2 != IntPtr.Zero) SafeRelease(pEnum2);
    }

    // ====================================================================
    // GetGCFreeRegions
    // ====================================================================

    [Fact]
    public void GetGCFreeRegions_ReturnsEnum()
    {
        if (SkipIfUnavailable()) return;
        using var dac13 = GetSosDac13();
        if (dac13 is null) { Output?.WriteLine("ISOSDacInterface13 not supported — skipping"); return; }

        HResult hr = dac13.GetGCFreeRegions(out IntPtr ppEnum);
        Output?.WriteLine($"GetGCFreeRegions: hr={hr}, ppEnum=0x{ppEnum:X}");

        if (hr.Succeeded && ppEnum != IntPtr.Zero)
        {
            try
            {
                HResult hrCount = GetEnumCount(ppEnum, out uint count);
                Output?.WriteLine($"  ISOSMemoryEnum::GetCount: hr={hrCount}, count={count}");
            }
            finally
            {
                SafeRelease(ppEnum);
            }
        }
    }

    [Fact]
    public void GetGCFreeRegions_CalledTwice()
    {
        if (SkipIfUnavailable()) return;
        using var dac13 = GetSosDac13();
        if (dac13 is null) { Output?.WriteLine("ISOSDacInterface13 not supported — skipping"); return; }

        HResult hr1 = dac13.GetGCFreeRegions(out IntPtr pEnum1);
        Output?.WriteLine($"GetGCFreeRegions (1st): hr={hr1}");
        if (hr1.Succeeded && pEnum1 != IntPtr.Zero) SafeRelease(pEnum1);

        HResult hr2 = dac13.GetGCFreeRegions(out IntPtr pEnum2);
        Output?.WriteLine($"GetGCFreeRegions (2nd): hr={hr2}");
        if (hr2.Succeeded && pEnum2 != IntPtr.Zero) SafeRelease(pEnum2);
    }

    // ====================================================================
    // LockedFlush
    // ====================================================================

    [Fact]
    public void LockedFlush_ReturnsSuccess()
    {
        if (SkipIfUnavailable()) return;
        using var dac13 = GetSosDac13();
        if (dac13 is null) { Output?.WriteLine("ISOSDacInterface13 not supported — skipping"); return; }

        HResult hr = dac13.LockedFlush();
        Output?.WriteLine($"LockedFlush: hr={hr}");
        Assert.True(hr.Succeeded, $"LockedFlush failed: hr=0x{hr.Value:X8}");
    }

    [Fact]
    public void LockedFlush_CalledTwice()
    {
        if (SkipIfUnavailable()) return;
        using var dac13 = GetSosDac13();
        if (dac13 is null) { Output?.WriteLine("ISOSDacInterface13 not supported — skipping"); return; }

        HResult hr1 = dac13.LockedFlush();
        HResult hr2 = dac13.LockedFlush();
        Output?.WriteLine($"LockedFlush (1st): hr={hr1}");
        Output?.WriteLine($"LockedFlush (2nd): hr={hr2}");
        Assert.True(hr1.Succeeded, $"LockedFlush (1st) failed: hr=0x{hr1.Value:X8}");
        Assert.True(hr2.Succeeded, $"LockedFlush (2nd) failed: hr=0x{hr2.Value:X8}");
    }

    [Fact]
    public void LockedFlush_ThenCallOtherMethods()
    {
        if (SkipIfUnavailable()) return;
        using var dac13 = GetSosDac13();
        if (dac13 is null) { Output?.WriteLine("ISOSDacInterface13 not supported — skipping"); return; }

        HResult hrFlush = dac13.LockedFlush();
        Output?.WriteLine($"LockedFlush: hr={hrFlush}");

        // After LockedFlush, other methods should still work
        HResult hrDLA = dac13.GetDomainLoaderAllocator(0, out ulong la);
        Output?.WriteLine($"GetDomainLoaderAllocator(0) after LockedFlush: hr={hrDLA}, la=0x{la:X}");

        // Also verify ISOSDacInterface base still works
        HResult hrTS = Fixture.SosDac.GetThreadStoreData(out var tsData);
        Output?.WriteLine($"GetThreadStoreData after LockedFlush: hr={hrTS}");
    }

    // ====================================================================
    // Cross-method: GetDomainLoaderAllocator + GetLoaderAllocatorHeaps
    // ====================================================================

    [Fact]
    public void GetLoaderAllocatorHeaps_FromValidDomain_QueryAndRetrieve()
    {
        if (SkipIfUnavailable()) return;
        using var dac13 = GetSosDac13();
        if (dac13 is null) { Output?.WriteLine("ISOSDacInterface13 not supported — skipping"); return; }

        ulong domain = GetValidDomainAddress();
        if (domain == 0) { Output?.WriteLine("No valid domain — skipping"); return; }

        HResult hrLA = dac13.GetDomainLoaderAllocator(domain, out ulong loaderAlloc);
        if (!hrLA.Succeeded || loaderAlloc == 0)
        {
            Output?.WriteLine($"GetDomainLoaderAllocator: hr={hrLA} — skipping heap walk");
            return;
        }

        // Query heap names count
        unsafe
        {
            HResult hrNames = dac13.GetLoaderAllocatorHeapNames(0, null, out int nameCount);
            Output?.WriteLine($"GetLoaderAllocatorHeapNames(count query): hr={hrNames}, needed={nameCount}");
        }

        // Query heap count
        HResult hrHeaps = dac13.GetLoaderAllocatorHeaps(loaderAlloc, Span<ulong>.Empty, Span<LoaderHeapKind>.Empty, out int heapCount);
        Output?.WriteLine($"GetLoaderAllocatorHeaps(count query): hr={hrHeaps}, needed={heapCount}");

        if ((!hrHeaps.Succeeded && hrHeaps.Value != HResult.S_FALSE) || heapCount <= 0)
        {
            Output?.WriteLine("Cannot get heap count — done");
            return;
        }

        // Retrieve heaps
        ulong[] heaps = new ulong[heapCount];
        LoaderHeapKind[] kinds = new LoaderHeapKind[heapCount];
        hrHeaps = dac13.GetLoaderAllocatorHeaps(loaderAlloc, heaps, kinds, out int actualCount);
        Output?.WriteLine($"GetLoaderAllocatorHeaps(retrieve): hr={hrHeaps}, actual={actualCount}");

        if (hrHeaps.Succeeded)
        {
            for (int i = 0; i < Math.Min(actualCount, heapCount); i++)
            {
                Output?.WriteLine($"  Heap[{i}]: 0x{heaps[i]:X} ({kinds[i]})");

                // Try traversing each heap
                if (heaps[i] != 0)
                {
                    HResult hrTraverse = dac13.TraverseLoaderHeap(heaps[i], kinds[i], IntPtr.Zero);
                    Output?.WriteLine($"    TraverseLoaderHeap(0x{heaps[i]:X}, {kinds[i]}, null): hr={hrTraverse}");
                }
            }
        }
    }

    // ====================================================================
    // Stress: rapid repeated calls
    // ====================================================================

    [Fact]
    public void GetDomainLoaderAllocator_RapidCalls()
    {
        if (SkipIfUnavailable()) return;
        using var dac13 = GetSosDac13();
        if (dac13 is null) { Output?.WriteLine("ISOSDacInterface13 not supported — skipping"); return; }

        int successCount = 0, failCount = 0;
        for (int i = 0; i < 50; i++)
        {
            ulong addr = (ulong)(i * 0x1000);
            HResult hr = dac13.GetDomainLoaderAllocator(addr, out _);
            if (hr.Succeeded) successCount++;
            else failCount++;
        }
        Output?.WriteLine($"GetDomainLoaderAllocator rapid calls (50 iterations): {successCount} success, {failCount} fail — no crashes");
    }

    [Fact]
    public void LockedFlush_RapidCalls()
    {
        if (SkipIfUnavailable()) return;
        using var dac13 = GetSosDac13();
        if (dac13 is null) { Output?.WriteLine("ISOSDacInterface13 not supported — skipping"); return; }

        int successCount = 0, failCount = 0;
        for (int i = 0; i < 100; i++)
        {
            HResult hr = dac13.LockedFlush();
            if (hr.Succeeded) successCount++;
            else failCount++;
        }
        Output?.WriteLine($"LockedFlush rapid calls (100 iterations): {successCount} success, {failCount} fail — no crashes");
        Assert.Equal(100, successCount);
    }

    // ====================================================================
    // Enum methods after LockedFlush
    // ====================================================================

    [Fact]
    public void EnumMethods_AfterLockedFlush()
    {
        if (SkipIfUnavailable()) return;
        using var dac13 = GetSosDac13();
        if (dac13 is null) { Output?.WriteLine("ISOSDacInterface13 not supported — skipping"); return; }

        dac13.LockedFlush();
        Output?.WriteLine("LockedFlush called");

        // GetHandleTableMemoryRegions after LockedFlush
        HResult hr1 = dac13.GetHandleTableMemoryRegions(out IntPtr pEnum1);
        Output?.WriteLine($"GetHandleTableMemoryRegions after LockedFlush: hr={hr1}");
        if (hr1.Succeeded && pEnum1 != IntPtr.Zero) SafeRelease(pEnum1);

        // GetGCBookkeepingMemoryRegions after LockedFlush
        HResult hr2 = dac13.GetGCBookkeepingMemoryRegions(out IntPtr pEnum2);
        Output?.WriteLine($"GetGCBookkeepingMemoryRegions after LockedFlush: hr={hr2}");
        if (hr2.Succeeded && pEnum2 != IntPtr.Zero) SafeRelease(pEnum2);

        // GetGCFreeRegions after LockedFlush
        HResult hr3 = dac13.GetGCFreeRegions(out IntPtr pEnum3);
        Output?.WriteLine($"GetGCFreeRegions after LockedFlush: hr={hr3}");
        if (hr3.Succeeded && pEnum3 != IntPtr.Zero) SafeRelease(pEnum3);
    }
}
