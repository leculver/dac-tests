using DacInterop;
using Xunit;
using Xunit.Abstractions;

namespace DacTests;

/// <summary>
/// Systematic tests for ISOSDacInterface8:
///   GetNumberGenerations(uint *pGenerations)
///   GetGenerationTable(uint cGenerations, DacpGenerationData *pData, uint *pNeeded)  [WKS]
///   GetFinalizationFillPointers(uint cFillPointers, CLRDATA_ADDRESS *pPtrs, uint *pNeeded)  [WKS]
///   GetGenerationTableSvr(CLRDATA_ADDRESS heapAddr, uint cGenerations, DacpGenerationData *pData, uint *pNeeded)  [SVR]
///   GetFinalizationFillPointersSvr(CLRDATA_ADDRESS heapAddr, uint cFillPointers, CLRDATA_ADDRESS *pPtrs, uint *pNeeded)  [SVR]
///   GetAssemblyLoadContext(CLRDATA_ADDRESS methodTable, CLRDATA_ADDRESS *assemblyLoadContext)
///
/// Each method is tested with valid, zero, garbage, and boundary inputs.
/// The WKS/SVR variants depend on the GC mode of the dump; we test both paths
/// but skip gracefully when the mode doesn't match.
/// </summary>
public class ISOSDacInterface8Tests : DacTestBase
{
    private const ulong GarbageAddr = 0xDEAD_BEEF_CAFE_BABEul;

    public ISOSDacInterface8Tests(DacTestFixture fixture, ITestOutputHelper output)
        : base(fixture, output) { }

    // ====================================================================
    // Helpers
    // ====================================================================

    private SosDac8? GetSosDac8()
    {
        IntPtr ptr = Fixture.Dac.QueryInterface(SosDac8.IID);
        return ptr != IntPtr.Zero ? new SosDac8(ptr) : null;
    }

    private bool IsServerGC()
    {
        HResult hr = Fixture.SosDac.GetGCHeapData(out var data);
        return hr.Succeeded && data.IsServerMode != 0;
    }

    private ulong GetFirstGcHeap()
    {
        HResult hr = Fixture.SosDac.GetGCHeapData(out var data);
        if (!hr.Succeeded || data.IsServerMode == 0 || data.HeapCount == 0) return 0;

        ulong[] heaps = new ulong[data.HeapCount];
        hr = Fixture.SosDac.GetGCHeapList(heaps, out uint needed);
        return (hr.Succeeded && needed > 0) ? heaps[0] : 0;
    }

    private ulong GetFirstMethodTable()
    {
        HResult hr = Fixture.SosDac.GetAppDomainStoreData(out var store);
        if (!hr.Succeeded || store.DomainCount == 0) return 0;

        ulong[] domains = new ulong[store.DomainCount];
        hr = Fixture.SosDac.GetAppDomainList(domains, out uint domainCount);
        if (!hr.Succeeded || domainCount == 0) return 0;

        ulong[] assemblies = new ulong[128];
        hr = Fixture.SosDac.GetAssemblyList(domains[0], assemblies, out int asmCount);
        if (!hr.Succeeded || asmCount == 0) return 0;

        ulong[] modules = new ulong[16];
        hr = Fixture.SosDac.GetAssemblyModuleList(assemblies[0], modules, out uint modCount);
        if (!hr.Succeeded || modCount == 0) return 0;

        // Walk tokens to find a valid MethodDesc, then get its MethodTable
        for (uint i = 1; i <= 30; i++)
        {
            uint token = 0x06000000 | i;
            hr = Fixture.SosDac.GetMethodDescFromToken(modules[0], token, out ulong md);
            if (!hr.Succeeded || md == 0) continue;

            hr = Fixture.SosDac.GetMethodDescData(md, 0, out var mdData);
            if (hr.Succeeded && mdData.MethodTablePtr != 0)
                return mdData.MethodTablePtr;
        }
        return 0;
    }

    // ====================================================================
    // Interface availability
    // ====================================================================

    [Fact]
    public void ISOSDacInterface8_CanBeQueried()
    {
        if (SkipIfUnavailable()) return;
        using var dac8 = GetSosDac8();
        Output?.WriteLine(dac8 is not null
            ? "ISOSDacInterface8 is available"
            : "ISOSDacInterface8 is NOT available (QI returned E_NOINTERFACE)");
    }

    // ====================================================================
    // GetNumberGenerations
    // ====================================================================

    [Fact]
    public void GetNumberGenerations_Valid()
    {
        if (SkipIfUnavailable()) return;
        using var dac8 = GetSosDac8();
        if (dac8 is null) { Output?.WriteLine("ISOSDacInterface8 not supported — skipping"); return; }

        HResult hr = dac8.GetNumberGenerations(out uint generations);
        Output?.WriteLine($"GetNumberGenerations: hr={hr}, generations={generations}");
        Assert.True(hr.Succeeded, $"GetNumberGenerations failed: {hr}");
        // .NET typically has 4+ generations (gen0, gen1, gen2, LOH, and possibly POH)
        Assert.True(generations >= 2, $"Expected at least 2 generations, got {generations}");
    }

    // ====================================================================
    // GetGenerationTable (WKS)
    // ====================================================================

    [Fact]
    public void GetGenerationTable_QueryNeeded()
    {
        if (SkipIfUnavailable()) return;
        using var dac8 = GetSosDac8();
        if (dac8 is null) { Output?.WriteLine("ISOSDacInterface8 not supported — skipping"); return; }

        // Pass empty span to query the needed count
        HResult hr = dac8.GetGenerationTable(Span<DacpGenerationData>.Empty, out uint needed);
        Output?.WriteLine($"GetGenerationTable(empty): hr={hr}, needed={needed}");

        if (IsServerGC())
        {
            Output?.WriteLine("Server GC — WKS GetGenerationTable may fail, that's expected");
        }
        else
        {
            // For WKS, this should either succeed or return a buffer-too-small indication
            Output?.WriteLine($"Workstation GC: needed={needed} generations");
        }
    }

    [Fact]
    public void GetGenerationTable_Valid()
    {
        if (SkipIfUnavailable()) return;
        using var dac8 = GetSosDac8();
        if (dac8 is null) { Output?.WriteLine("ISOSDacInterface8 not supported — skipping"); return; }

        if (IsServerGC())
        {
            Output?.WriteLine("Server GC — skipping WKS GetGenerationTable");
            return;
        }

        // First get the count
        HResult hr = dac8.GetNumberGenerations(out uint numGens);
        if (!hr.Succeeded || numGens == 0) { Output?.WriteLine($"GetNumberGenerations failed: {hr}"); return; }

        DacpGenerationData[] data = new DacpGenerationData[numGens];
        hr = dac8.GetGenerationTable(data, out uint needed);
        Output?.WriteLine($"GetGenerationTable(count={numGens}): hr={hr}, needed={needed}");

        if (hr.Succeeded)
        {
            for (int i = 0; i < Math.Min(needed, numGens); i++)
            {
                Output?.WriteLine($"  Gen[{i}]: StartSegment=0x{data[i].StartSegment:X}, AllocStart=0x{data[i].AllocationStart:X}, " +
                    $"AllocCtxPtr=0x{data[i].AllocContextPtr:X}, AllocCtxLimit=0x{data[i].AllocContextLimit:X}");
            }
        }
    }

    [Fact]
    public void GetGenerationTable_OversizedBuffer()
    {
        if (SkipIfUnavailable()) return;
        using var dac8 = GetSosDac8();
        if (dac8 is null) { Output?.WriteLine("ISOSDacInterface8 not supported — skipping"); return; }

        // Pass a buffer much larger than needed — should not crash
        DacpGenerationData[] data = new DacpGenerationData[64];
        HResult hr = dac8.GetGenerationTable(data, out uint needed);
        Output?.WriteLine($"GetGenerationTable(oversized=64): hr={hr}, needed={needed}");
    }

    // ====================================================================
    // GetFinalizationFillPointers (WKS)
    // ====================================================================

    [Fact]
    public void GetFinalizationFillPointers_QueryNeeded()
    {
        if (SkipIfUnavailable()) return;
        using var dac8 = GetSosDac8();
        if (dac8 is null) { Output?.WriteLine("ISOSDacInterface8 not supported — skipping"); return; }

        HResult hr = dac8.GetFinalizationFillPointers(Span<ulong>.Empty, out uint needed);
        Output?.WriteLine($"GetFinalizationFillPointers(empty): hr={hr}, needed={needed}");

        if (IsServerGC())
        {
            Output?.WriteLine("Server GC — WKS GetFinalizationFillPointers may fail");
        }
        else
        {
            Output?.WriteLine($"Workstation GC: needed={needed} fill pointers");
        }
    }

    [Fact]
    public void GetFinalizationFillPointers_Valid()
    {
        if (SkipIfUnavailable()) return;
        using var dac8 = GetSosDac8();
        if (dac8 is null) { Output?.WriteLine("ISOSDacInterface8 not supported — skipping"); return; }

        if (IsServerGC())
        {
            Output?.WriteLine("Server GC — skipping WKS GetFinalizationFillPointers");
            return;
        }

        // Query needed first
        HResult hr = dac8.GetFinalizationFillPointers(Span<ulong>.Empty, out uint needed);
        if (!hr.Succeeded && needed == 0)
        {
            // Try with a reasonable buffer
            needed = 16;
        }

        ulong[] pointers = new ulong[Math.Max(needed, 16)];
        hr = dac8.GetFinalizationFillPointers(pointers, out uint actualNeeded);
        Output?.WriteLine($"GetFinalizationFillPointers(count={pointers.Length}): hr={hr}, needed={actualNeeded}");

        if (hr.Succeeded)
        {
            for (int i = 0; i < Math.Min(actualNeeded, (uint)pointers.Length); i++)
            {
                Output?.WriteLine($"  FillPtr[{i}]: 0x{pointers[i]:X}");
            }
        }
    }

    [Fact]
    public void GetFinalizationFillPointers_OversizedBuffer()
    {
        if (SkipIfUnavailable()) return;
        using var dac8 = GetSosDac8();
        if (dac8 is null) { Output?.WriteLine("ISOSDacInterface8 not supported — skipping"); return; }

        ulong[] pointers = new ulong[128];
        HResult hr = dac8.GetFinalizationFillPointers(pointers, out uint needed);
        Output?.WriteLine($"GetFinalizationFillPointers(oversized=128): hr={hr}, needed={needed}");
    }

    // ====================================================================
    // GetGenerationTableSvr (SVR)
    // ====================================================================

    [Fact]
    public void GetGenerationTableSvr_Valid()
    {
        if (SkipIfUnavailable()) return;
        using var dac8 = GetSosDac8();
        if (dac8 is null) { Output?.WriteLine("ISOSDacInterface8 not supported — skipping"); return; }

        if (!IsServerGC())
        {
            Output?.WriteLine("Workstation GC — skipping SVR GetGenerationTableSvr");
            return;
        }

        ulong heap = GetFirstGcHeap();
        if (heap == 0) { Output?.WriteLine("No GC heap found — skipping"); return; }

        HResult hr = dac8.GetNumberGenerations(out uint numGens);
        if (!hr.Succeeded || numGens == 0) { Output?.WriteLine($"GetNumberGenerations failed: {hr}"); return; }

        DacpGenerationData[] data = new DacpGenerationData[numGens];
        hr = dac8.GetGenerationTableSvr(heap, data, out uint needed);
        Output?.WriteLine($"GetGenerationTableSvr(heap=0x{heap:X}, count={numGens}): hr={hr}, needed={needed}");

        if (hr.Succeeded)
        {
            for (int i = 0; i < Math.Min(needed, numGens); i++)
            {
                Output?.WriteLine($"  Gen[{i}]: StartSegment=0x{data[i].StartSegment:X}, AllocStart=0x{data[i].AllocationStart:X}");
            }
        }
    }

    [Fact]
    public void GetGenerationTableSvr_ZeroHeap()
    {
        if (SkipIfUnavailable()) return;
        using var dac8 = GetSosDac8();
        if (dac8 is null) { Output?.WriteLine("ISOSDacInterface8 not supported — skipping"); return; }

        DacpGenerationData[] data = new DacpGenerationData[8];
        HResult hr = dac8.GetGenerationTableSvr(0, data, out uint needed);
        Output?.WriteLine($"GetGenerationTableSvr(0): hr={hr}, needed={needed}");
        // Should return error for zero heap address, not crash
    }

    [Fact]
    public void GetGenerationTableSvr_GarbageHeap()
    {
        if (SkipIfUnavailable()) return;
        using var dac8 = GetSosDac8();
        if (dac8 is null) { Output?.WriteLine("ISOSDacInterface8 not supported — skipping"); return; }

        DacpGenerationData[] data = new DacpGenerationData[8];
        HResult hr = dac8.GetGenerationTableSvr(GarbageAddr, data, out uint needed);
        Output?.WriteLine($"GetGenerationTableSvr(garbage=0x{GarbageAddr:X}): hr={hr}, needed={needed}");
        Assert.False(hr.Succeeded, "GetGenerationTableSvr(garbage) should fail");
    }

    [Fact]
    public void GetGenerationTableSvr_EmptyBuffer()
    {
        if (SkipIfUnavailable()) return;
        using var dac8 = GetSosDac8();
        if (dac8 is null) { Output?.WriteLine("ISOSDacInterface8 not supported — skipping"); return; }

        if (!IsServerGC())
        {
            Output?.WriteLine("Workstation GC — skipping SVR test");
            return;
        }

        ulong heap = GetFirstGcHeap();
        if (heap == 0) { Output?.WriteLine("No GC heap found — skipping"); return; }

        HResult hr = dac8.GetGenerationTableSvr(heap, Span<DacpGenerationData>.Empty, out uint needed);
        Output?.WriteLine($"GetGenerationTableSvr(heap=0x{heap:X}, empty): hr={hr}, needed={needed}");
        // Should not crash even with zero-length buffer
    }

    // ====================================================================
    // GetFinalizationFillPointersSvr (SVR)
    // ====================================================================

    [Fact]
    public void GetFinalizationFillPointersSvr_Valid()
    {
        if (SkipIfUnavailable()) return;
        using var dac8 = GetSosDac8();
        if (dac8 is null) { Output?.WriteLine("ISOSDacInterface8 not supported — skipping"); return; }

        if (!IsServerGC())
        {
            Output?.WriteLine("Workstation GC — skipping SVR GetFinalizationFillPointersSvr");
            return;
        }

        ulong heap = GetFirstGcHeap();
        if (heap == 0) { Output?.WriteLine("No GC heap found — skipping"); return; }

        ulong[] pointers = new ulong[16];
        HResult hr = dac8.GetFinalizationFillPointersSvr(heap, pointers, out uint needed);
        Output?.WriteLine($"GetFinalizationFillPointersSvr(heap=0x{heap:X}, count=16): hr={hr}, needed={needed}");

        if (hr.Succeeded)
        {
            for (int i = 0; i < Math.Min(needed, (uint)pointers.Length); i++)
            {
                Output?.WriteLine($"  FillPtr[{i}]: 0x{pointers[i]:X}");
            }
        }
    }

    [Fact]
    public void GetFinalizationFillPointersSvr_ZeroHeap()
    {
        if (SkipIfUnavailable()) return;
        using var dac8 = GetSosDac8();
        if (dac8 is null) { Output?.WriteLine("ISOSDacInterface8 not supported — skipping"); return; }

        ulong[] pointers = new ulong[16];
        HResult hr = dac8.GetFinalizationFillPointersSvr(0, pointers, out uint needed);
        Output?.WriteLine($"GetFinalizationFillPointersSvr(0): hr={hr}, needed={needed}");
        // Should return error, not crash
    }

    /// <summary>
    /// DAC CRASH: GetFinalizationFillPointersSvr(0xDEADBEEFCAFEBABE) crashes the process.
    /// Input: heapAddr = garbage (0xDEADBEEFCAFEBABE)
    /// The DAC attempts to resolve the heap address as a gc_heap pointer and dereferences
    /// invalid memory, causing a SIGSEGV.
    /// </summary>
    [Fact]
    public void GetFinalizationFillPointersSvr_GarbageHeap()
    {
        if (SkipIfUnavailable()) return;
        using var dac8 = GetSosDac8();
        if (dac8 is null) { Output?.WriteLine("ISOSDacInterface8 not supported — skipping"); return; }

        ulong[] pointers = new ulong[16];
        HResult hr = dac8.GetFinalizationFillPointersSvr(GarbageAddr, pointers, out uint needed);
        Output?.WriteLine($"GetFinalizationFillPointersSvr(garbage=0x{GarbageAddr:X}): hr={hr}, needed={needed}");
        Assert.False(hr.Succeeded, "GetFinalizationFillPointersSvr(garbage) should fail");
    }

    [Fact]
    public void GetFinalizationFillPointersSvr_EmptyBuffer()
    {
        if (SkipIfUnavailable()) return;
        using var dac8 = GetSosDac8();
        if (dac8 is null) { Output?.WriteLine("ISOSDacInterface8 not supported — skipping"); return; }

        if (!IsServerGC())
        {
            Output?.WriteLine("Workstation GC — skipping SVR test");
            return;
        }

        ulong heap = GetFirstGcHeap();
        if (heap == 0) { Output?.WriteLine("No GC heap found — skipping"); return; }

        HResult hr = dac8.GetFinalizationFillPointersSvr(heap, Span<ulong>.Empty, out uint needed);
        Output?.WriteLine($"GetFinalizationFillPointersSvr(heap=0x{heap:X}, empty): hr={hr}, needed={needed}");
        // Should not crash
    }

    // ====================================================================
    // GetAssemblyLoadContext — valid MethodTable
    // ====================================================================

    [Fact]
    public void GetAssemblyLoadContext_ValidMethodTable()
    {
        if (SkipIfUnavailable()) return;
        using var dac8 = GetSosDac8();
        if (dac8 is null) { Output?.WriteLine("ISOSDacInterface8 not supported — skipping"); return; }

        ulong mt = GetFirstMethodTable();
        if (mt == 0) { Output?.WriteLine("No MethodTable found — skipping"); return; }

        HResult hr = dac8.GetAssemblyLoadContext(mt, out ulong alc);
        Output?.WriteLine($"GetAssemblyLoadContext(mt=0x{mt:X}): hr={hr}, alc=0x{alc:X}");
        // The default ALC or a valid ALC address — any result is fine as long as no crash
    }

    [Fact]
    public void GetAssemblyLoadContext_ZeroMethodTable()
    {
        if (SkipIfUnavailable()) return;
        using var dac8 = GetSosDac8();
        if (dac8 is null) { Output?.WriteLine("ISOSDacInterface8 not supported — skipping"); return; }

        HResult hr = dac8.GetAssemblyLoadContext(0, out ulong alc);
        Output?.WriteLine($"GetAssemblyLoadContext(0): hr={hr}, alc=0x{alc:X}");
        Assert.False(hr.Succeeded, "GetAssemblyLoadContext(0) should fail");
    }

    [Fact]
    public void GetAssemblyLoadContext_GarbageMethodTable()
    {
        if (SkipIfUnavailable()) return;
        using var dac8 = GetSosDac8();
        if (dac8 is null) { Output?.WriteLine("ISOSDacInterface8 not supported — skipping"); return; }

        HResult hr = dac8.GetAssemblyLoadContext(GarbageAddr, out ulong alc);
        Output?.WriteLine($"GetAssemblyLoadContext(garbage=0x{GarbageAddr:X}): hr={hr}, alc=0x{alc:X}");
        Assert.False(hr.Succeeded, "GetAssemblyLoadContext(garbage) should fail");
    }

    [Fact]
    public void GetAssemblyLoadContext_SmallAddress()
    {
        if (SkipIfUnavailable()) return;
        using var dac8 = GetSosDac8();
        if (dac8 is null) { Output?.WriteLine("ISOSDacInterface8 not supported — skipping"); return; }

        HResult hr = dac8.GetAssemblyLoadContext(0x1000, out ulong alc);
        Output?.WriteLine($"GetAssemblyLoadContext(0x1000): hr={hr}, alc=0x{alc:X}");
        Assert.False(hr.Succeeded, "GetAssemblyLoadContext(0x1000) should fail");
    }

    /// <summary>
    /// DAC CRASH: GetAssemblyLoadContext(0xFFFFFFFFFFFFFFFF) crashes the process.
    /// Input: methodTable = ulong.MaxValue
    /// The DAC attempts to read memory at the max address, causing a SIGSEGV.
    /// </summary>
    [Fact]
    public void GetAssemblyLoadContext_MaxAddress()
    {
        if (SkipIfUnavailable()) return;
        using var dac8 = GetSosDac8();
        if (dac8 is null) { Output?.WriteLine("ISOSDacInterface8 not supported — skipping"); return; }

        HResult hr = dac8.GetAssemblyLoadContext(ulong.MaxValue, out ulong alc);
        Output?.WriteLine($"GetAssemblyLoadContext(MaxValue): hr={hr}, alc=0x{alc:X}");
    }

    [Fact]
    public void GetAssemblyLoadContext_MultipleMethodTables()
    {
        if (SkipIfUnavailable()) return;
        using var dac8 = GetSosDac8();
        if (dac8 is null) { Output?.WriteLine("ISOSDacInterface8 not supported — skipping"); return; }

        HResult hr = Fixture.SosDac.GetAppDomainStoreData(out var store);
        if (!hr.Succeeded || store.DomainCount == 0) { Output?.WriteLine("No domains — skipping"); return; }

        ulong[] domains = new ulong[store.DomainCount];
        hr = Fixture.SosDac.GetAppDomainList(domains, out uint domainCount);
        if (!hr.Succeeded || domainCount == 0) { Output?.WriteLine("No domains — skipping"); return; }

        int tested = 0;
        ulong[] assemblies = new ulong[128];
        hr = Fixture.SosDac.GetAssemblyList(domains[0], assemblies, out int asmCount);
        if (!hr.Succeeded || asmCount == 0) { Output?.WriteLine("No assemblies — skipping"); return; }

        foreach (ulong asm in assemblies[..Math.Min(asmCount, 5)])
        {
            ulong[] modules = new ulong[16];
            hr = Fixture.SosDac.GetAssemblyModuleList(asm, modules, out uint modCount);
            if (!hr.Succeeded) continue;

            foreach (ulong mod in modules[..(int)Math.Min(modCount, 3)])
            {
                for (uint i = 1; i <= 10; i++)
                {
                    uint token = 0x06000000 | i;
                    hr = Fixture.SosDac.GetMethodDescFromToken(mod, token, out ulong md);
                    if (!hr.Succeeded || md == 0) continue;

                    hr = Fixture.SosDac.GetMethodDescData(md, 0, out var mdData);
                    if (!hr.Succeeded || mdData.MethodTablePtr == 0) continue;

                    hr = dac8.GetAssemblyLoadContext(mdData.MethodTablePtr, out ulong alc);
                    Output?.WriteLine($"  MT=0x{mdData.MethodTablePtr:X}: hr={hr}, alc=0x{alc:X}");
                    tested++;
                    if (tested >= 10) break;
                }
                if (tested >= 10) break;
            }
            if (tested >= 10) break;
        }
        Output?.WriteLine($"Tested {tested} MethodTables without crash");
        Assert.True(tested > 0, "Should have found at least one MethodTable to test");
    }

    // ====================================================================
    // Boundary: MaxValue addresses for SVR methods
    // ====================================================================

    [Fact]
    public void GetGenerationTableSvr_MaxAddress()
    {
        if (SkipIfUnavailable()) return;
        using var dac8 = GetSosDac8();
        if (dac8 is null) { Output?.WriteLine("ISOSDacInterface8 not supported — skipping"); return; }

        DacpGenerationData[] data = new DacpGenerationData[8];
        HResult hr = dac8.GetGenerationTableSvr(ulong.MaxValue, data, out uint needed);
        Output?.WriteLine($"GetGenerationTableSvr(MaxValue): hr={hr}, needed={needed}");
        Assert.False(hr.Succeeded, "GetGenerationTableSvr(MaxValue) should fail");
    }

    /// <summary>
    /// DAC CRASH: GetFinalizationFillPointersSvr(0xFFFFFFFFFFFFFFFF) crashes the process.
    /// Input: heapAddr = ulong.MaxValue
    /// The DAC attempts to read memory at the max address, causing a SIGSEGV.
    /// </summary>
    [Fact]
    public void GetFinalizationFillPointersSvr_MaxAddress()
    {
        if (SkipIfUnavailable()) return;
        using var dac8 = GetSosDac8();
        if (dac8 is null) { Output?.WriteLine("ISOSDacInterface8 not supported — skipping"); return; }

        ulong[] pointers = new ulong[16];
        HResult hr = dac8.GetFinalizationFillPointersSvr(ulong.MaxValue, pointers, out uint needed);
        Output?.WriteLine($"GetFinalizationFillPointersSvr(MaxValue): hr={hr}, needed={needed}");
        Assert.False(hr.Succeeded, "GetFinalizationFillPointersSvr(MaxValue) should fail");
    }

    // ====================================================================
    // Boundary: misaligned addresses for GetAssemblyLoadContext
    // ====================================================================

    [Fact]
    public void GetAssemblyLoadContext_MisalignedAddress()
    {
        if (SkipIfUnavailable()) return;
        using var dac8 = GetSosDac8();
        if (dac8 is null) { Output?.WriteLine("ISOSDacInterface8 not supported — skipping"); return; }

        ulong mt = GetFirstMethodTable();
        if (mt == 0) { Output?.WriteLine("No MethodTable found — skipping"); return; }

        HResult hr = dac8.GetAssemblyLoadContext(mt + 1, out ulong alc);
        Output?.WriteLine($"GetAssemblyLoadContext(misaligned=0x{mt + 1:X}): hr={hr}, alc=0x{alc:X}");
        // Misaligned should not crash
    }
}
