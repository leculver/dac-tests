using System.Runtime.InteropServices;
using DacInterop;
using Xunit;
using Xunit.Abstractions;

namespace DacTests;

/// <summary>
/// Systematic tests for ISOSDacInterface — Group 4:
///   GetGCHeapData, GetGCHeapList, GetGCHeapDetails, GetGCHeapStaticData,
///   GetHeapSegmentData, GetOOMData, GetOOMStaticData,
///   GetHeapAnalyzeData, GetHeapAnalyzeStaticData, GetUsefulGlobals
///
/// Each method is tested with:
///   1. Valid inputs (obtained by walking real data from the dump)
///   2. Zero/null address (should return E_INVALIDARG or E_FAIL, not crash)
///   3. Garbage address (should return error, not crash)
/// </summary>
public class ISOSDacInterfaceTests_Group4 : DacTestBase
{
    private const ulong GarbageAddr = 0xDEAD_BEEF_CAFE_BABEul;

    public ISOSDacInterfaceTests_Group4(DacTestFixture fixture, ITestOutputHelper output)
        : base(fixture, output) { }

    // ====================================================================
    // Helpers
    // ====================================================================

    private DacpGcHeapData GetGcHeapData()
    {
        HResult hr = Fixture.SosDac.GetGCHeapData(out var data);
        Assert.True(hr.Succeeded, $"GetGCHeapData prerequisite failed: {hr}");
        return data;
    }

    /// <summary>
    /// Returns the first GC heap address. For workstation GC this comes from
    /// GetGCHeapStaticData; for server GC from GetGCHeapList.
    /// </summary>
    private ulong GetFirstGcHeap()
    {
        var gcData = GetGcHeapData();
        if (gcData.IsServerMode != 0 && gcData.HeapCount > 0)
        {
            ulong[] heaps = new ulong[gcData.HeapCount];
            HResult hr = Fixture.SosDac.GetGCHeapList(heaps, out uint needed);
            if (hr.Succeeded && needed > 0 && heaps[0] != 0)
                return heaps[0];
        }
        return 0;
    }

    /// <summary>
    /// Gets valid GC heap details using either GetGCHeapStaticData (workstation)
    /// or GetGCHeapDetails (server).
    /// </summary>
    private bool TryGetGcHeapDetails(out DacpGcHeapDetails details)
    {
        var gcData = GetGcHeapData();
        if (gcData.IsServerMode == 0)
        {
            HResult hr = Fixture.SosDac.GetGCHeapStaticData(out details);
            return hr.Succeeded;
        }
        else
        {
            ulong heap = GetFirstGcHeap();
            if (heap == 0)
            {
                details = default;
                return false;
            }
            HResult hr = Fixture.SosDac.GetGCHeapDetails(heap, out details);
            return hr.Succeeded;
        }
    }

    /// <summary>
    /// Gets a valid heap segment address from the GC heap details.
    /// Walks generation table to find the first non-zero segment.
    /// </summary>
    private ulong GetFirstHeapSegment()
    {
        if (!TryGetGcHeapDetails(out var details))
            return 0;

        // Check generation table for segments
        for (int gen = 0; gen < 4; gen++)
        {
            var genData = details.GetGenerationTable(gen);
            if (genData.StartSegment != 0)
                return genData.StartSegment;
        }

        // Also check EphemeralHeapSegment
        if (details.EphemeralHeapSegment != 0)
            return details.EphemeralHeapSegment;

        return 0;
    }

    // ====================================================================
    // GetGCHeapData
    // ====================================================================

    [Fact]
    public void GetGCHeapData_Valid()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetGCHeapData(out var data);
        Assert.True(hr.Succeeded, $"GetGCHeapData failed: {hr}");
        Output?.WriteLine($"ServerGC={data.IsServerMode}, HeapCount={data.HeapCount}, MaxGen={data.MaxGeneration}, StructuresValid={data.GcStructuresValid}");

        // Basic sanity: MaxGeneration is typically 2 (gen0, gen1, gen2)
        Assert.True(data.MaxGeneration >= 1, $"MaxGeneration should be >= 1, got {data.MaxGeneration}");
        Assert.True(data.HeapCount >= 1, $"HeapCount should be >= 1, got {data.HeapCount}");
    }

    // ====================================================================
    // GetGCHeapList
    // ====================================================================

    [Fact]
    public void GetGCHeapList_Valid()
    {
        if (SkipIfUnavailable()) return;

        var gcData = GetGcHeapData();
        ulong[] heaps = new ulong[Math.Max(gcData.HeapCount, 1)];
        HResult hr = Fixture.SosDac.GetGCHeapList(heaps, out uint needed);

        if (gcData.IsServerMode != 0)
        {
            Assert.True(hr.Succeeded, $"GetGCHeapList failed in server mode: {hr}");
            Assert.True(needed > 0, "Server GC should return at least one heap");
            Output?.WriteLine($"Server GC: {needed} heaps, first=0x{heaps[0]:X}");
        }
        else
        {
            // Workstation GC may return E_FAIL or succeed with count 0
            Output?.WriteLine($"Workstation GC: GetGCHeapList returned {hr}, needed={needed}");
        }
    }

    [Fact]
    public void GetGCHeapList_EmptyBuffer()
    {
        if (SkipIfUnavailable()) return;

        // Pass empty span — should not crash, returns needed count
        HResult hr = Fixture.SosDac.GetGCHeapList(Span<ulong>.Empty, out uint needed);
        Output?.WriteLine($"GetGCHeapList(empty): hr={hr}, needed={needed}");
        // Just verifying no crash
    }

    // ====================================================================
    // GetGCHeapDetails
    // ====================================================================

    [Fact]
    public void GetGCHeapDetails_Valid()
    {
        if (SkipIfUnavailable()) return;

        var gcData = GetGcHeapData();
        if (gcData.IsServerMode == 0)
        {
            Output?.WriteLine("Workstation GC — skipping GetGCHeapDetails (use GetGCHeapStaticData instead)");
            return;
        }

        ulong heap = GetFirstGcHeap();
        Assert.True(heap != 0, "Could not find a GC heap address");

        HResult hr = Fixture.SosDac.GetGCHeapDetails(heap, out var details);
        Assert.True(hr.Succeeded, $"GetGCHeapDetails(0x{heap:X}) failed: {hr}");
        Output?.WriteLine($"HeapAddr=0x{details.HeapAddr:X}, Lowest=0x{details.LowestAddress:X}, Highest=0x{details.HighestAddress:X}");
    }

    [Fact]
    public void GetGCHeapDetails_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetGCHeapDetails(0, out var details);
        Output?.WriteLine($"GetGCHeapDetails(0): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void GetGCHeapDetails_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetGCHeapDetails(GarbageAddr, out var details);
        Output?.WriteLine($"GetGCHeapDetails(garbage): hr={hr}");
        // Should return error, not crash
    }

    // ====================================================================
    // GetGCHeapStaticData
    // ====================================================================

    [Fact]
    public void GetGCHeapStaticData_Valid()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetGCHeapStaticData(out var details);
        var gcData = GetGcHeapData();

        if (gcData.IsServerMode == 0)
        {
            Assert.True(hr.Succeeded, $"GetGCHeapStaticData failed for workstation GC: {hr}");
            Output?.WriteLine($"HeapAddr=0x{details.HeapAddr:X}, Lowest=0x{details.LowestAddress:X}, Highest=0x{details.HighestAddress:X}");
            Output?.WriteLine($"EphemeralSeg=0x{details.EphemeralHeapSegment:X}, CardTable=0x{details.CardTable:X}");

            // Walk generation table
            for (int gen = 0; gen < 4; gen++)
            {
                var genData = details.GetGenerationTable(gen);
                Output?.WriteLine($"  Gen{gen}: StartSeg=0x{genData.StartSegment:X}, AllocStart=0x{genData.AllocationStart:X}");
            }
        }
        else
        {
            // Server GC: GetGCHeapStaticData typically returns E_FAIL
            Output?.WriteLine($"Server GC: GetGCHeapStaticData returned {hr}");
        }
    }

    // ====================================================================
    // GetHeapSegmentData
    // ====================================================================

    [Fact]
    public void GetHeapSegmentData_Valid()
    {
        if (SkipIfUnavailable()) return;

        ulong seg = GetFirstHeapSegment();
        if (seg == 0)
        {
            Output?.WriteLine("Could not find a valid heap segment — skipping");
            return;
        }

        HResult hr = Fixture.SosDac.GetHeapSegmentData(seg, out var data);
        Assert.True(hr.Succeeded, $"GetHeapSegmentData(0x{seg:X}) failed: {hr}");
        Output?.WriteLine($"Seg=0x{data.SegmentAddr:X}, Mem=0x{data.Mem:X}, Allocated=0x{data.Allocated:X}, Committed=0x{data.Committed:X}");
        Output?.WriteLine($"Next=0x{data.Next:X}, GcHeap=0x{data.GcHeap:X}, Flags=0x{data.Flags:X}");
    }

    [Fact]
    public void GetHeapSegmentData_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetHeapSegmentData(0, out var data);
        Output?.WriteLine($"GetHeapSegmentData(0): hr={hr}");
        Assert.False(hr.Succeeded, "GetHeapSegmentData(0) should fail");
    }

    [Fact]
    public void GetHeapSegmentData_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetHeapSegmentData(GarbageAddr, out var data);
        Output?.WriteLine($"GetHeapSegmentData(garbage): hr={hr}");
        Assert.False(hr.Succeeded, "GetHeapSegmentData(garbage) should fail");
    }

    [Fact]
    public void GetHeapSegmentData_WalkChain()
    {
        if (SkipIfUnavailable()) return;

        ulong seg = GetFirstHeapSegment();
        if (seg == 0)
        {
            Output?.WriteLine("Could not find a valid heap segment — skipping");
            return;
        }

        int count = 0;
        const int maxSegments = 1000; // safety limit
        ulong current = seg;

        while (current != 0 && count < maxSegments)
        {
            HResult hr = Fixture.SosDac.GetHeapSegmentData(current, out var data);
            if (!hr.Succeeded) break;

            Output?.WriteLine($"  Segment[{count}]: addr=0x{data.SegmentAddr:X}, mem=0x{data.Mem:X}, alloc=0x{data.Allocated:X}, next=0x{data.Next:X}");
            current = data.Next;
            count++;
        }

        Output?.WriteLine($"Walked {count} segments in chain");
        Assert.True(count >= 1, "Should have at least one segment");
    }

    // ====================================================================
    // GetOOMData
    // ====================================================================

    [Fact]
    public void GetOOMData_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetOOMData(0, out var data);
        Output?.WriteLine($"GetOOMData(0): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void GetOOMData_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetOOMData(GarbageAddr, out var data);
        Output?.WriteLine($"GetOOMData(garbage): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void GetOOMData_ValidHeap()
    {
        if (SkipIfUnavailable()) return;

        // OOM data is per-heap; try passing the GC heap address if server mode
        ulong heap = GetFirstGcHeap();
        if (heap == 0)
        {
            Output?.WriteLine("No GC heap address (workstation mode) — use GetOOMStaticData instead");
            return;
        }

        HResult hr = Fixture.SosDac.GetOOMData(heap, out var data);
        Output?.WriteLine($"GetOOMData(0x{heap:X}): hr={hr}, Reason={data.Reason}, AllocSize={data.AllocSize}");
    }

    // ====================================================================
    // GetOOMStaticData
    // ====================================================================

    [Fact]
    public void GetOOMStaticData_Valid()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetOOMStaticData(out var data);
        // OOM data may return E_FAIL if no OOM occurred — that's fine
        Output?.WriteLine($"GetOOMStaticData: hr={hr}, Reason={data.Reason}, AllocSize={data.AllocSize}");
    }

    // ====================================================================
    // GetHeapAnalyzeData
    // ====================================================================

    [Fact]
    public void GetHeapAnalyzeData_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetHeapAnalyzeData(0, out var data);
        Output?.WriteLine($"GetHeapAnalyzeData(0): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void GetHeapAnalyzeData_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetHeapAnalyzeData(GarbageAddr, out var data);
        Output?.WriteLine($"GetHeapAnalyzeData(garbage): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void GetHeapAnalyzeData_ValidHeap()
    {
        if (SkipIfUnavailable()) return;

        ulong heap = GetFirstGcHeap();
        if (heap == 0)
        {
            Output?.WriteLine("No GC heap address (workstation mode) — use GetHeapAnalyzeStaticData instead");
            return;
        }

        HResult hr = Fixture.SosDac.GetHeapAnalyzeData(heap, out var data);
        Output?.WriteLine($"GetHeapAnalyzeData(0x{heap:X}): hr={hr}, Success={data.HeapAnalyzeSuccess}");
    }

    // ====================================================================
    // GetHeapAnalyzeStaticData
    // ====================================================================

    [Fact]
    public void GetHeapAnalyzeStaticData_Valid()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetHeapAnalyzeStaticData(out var data);
        Output?.WriteLine($"GetHeapAnalyzeStaticData: hr={hr}, Success={data.HeapAnalyzeSuccess}");
        Output?.WriteLine($"  HeapAddr=0x{data.HeapAddr:X}, InternalRootArray=0x{data.InternalRootArray:X}, Index={data.InternalRootArrayIndex}");
    }

    // ====================================================================
    // GetUsefulGlobals
    // ====================================================================

    [Fact]
    public void GetUsefulGlobals_Valid()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetUsefulGlobals(out var data);
        Assert.True(hr.Succeeded, $"GetUsefulGlobals failed: {hr}");
        Output?.WriteLine($"ObjectMethodTable=0x{data.ObjectMethodTable:X}");
        Output?.WriteLine($"StringMethodTable=0x{data.StringMethodTable:X}");
        Output?.WriteLine($"ExceptionMethodTable=0x{data.ExceptionMethodTable:X}");
        Output?.WriteLine($"FreeMethodTable=0x{data.FreeMethodTable:X}");

        // These should all be non-zero in a valid .NET dump
        Assert.True(data.ObjectMethodTable != 0, "ObjectMethodTable should not be zero");
        Assert.True(data.StringMethodTable != 0, "StringMethodTable should not be zero");
    }

    // ====================================================================
    // Integration: GC heap walk
    // ====================================================================

    [Fact]
    public void GCHeap_FullWalk_NoErrors()
    {
        if (SkipIfUnavailable()) return;

        var gcData = GetGcHeapData();
        Output?.WriteLine($"GC mode: {(gcData.IsServerMode != 0 ? "Server" : "Workstation")}, Heaps={gcData.HeapCount}");

        if (gcData.IsServerMode == 0)
        {
            // Workstation: use static data
            HResult hr = Fixture.SosDac.GetGCHeapStaticData(out var details);
            Assert.True(hr.Succeeded, $"GetGCHeapStaticData failed: {hr}");
            WalkHeapDetails("Heap[0]", details);
        }
        else
        {
            // Server: walk each heap
            ulong[] heaps = new ulong[gcData.HeapCount];
            HResult hr = Fixture.SosDac.GetGCHeapList(heaps, out uint needed);
            Assert.True(hr.Succeeded, $"GetGCHeapList failed: {hr}");

            for (int i = 0; i < (int)needed; i++)
            {
                hr = Fixture.SosDac.GetGCHeapDetails(heaps[i], out var details);
                Assert.True(hr.Succeeded, $"GetGCHeapDetails(0x{heaps[i]:X}) failed: {hr}");
                WalkHeapDetails($"Heap[{i}]", details);
            }
        }
    }

    private void WalkHeapDetails(string label, DacpGcHeapDetails details)
    {
        Output?.WriteLine($"{label}: Lowest=0x{details.LowestAddress:X}, Highest=0x{details.HighestAddress:X}");

        int totalSegments = 0;
        for (int gen = 0; gen < 4; gen++)
        {
            var genData = details.GetGenerationTable(gen);
            ulong seg = genData.StartSegment;
            int segCount = 0;
            while (seg != 0 && segCount < 500)
            {
                HResult hr = Fixture.SosDac.GetHeapSegmentData(seg, out var segData);
                if (!hr.Succeeded) break;
                seg = segData.Next;
                segCount++;
            }
            totalSegments += segCount;
            Output?.WriteLine($"  {label} Gen{gen}: {segCount} segments, StartSeg=0x{genData.StartSegment:X}");
        }
        Output?.WriteLine($"  {label} total segments: {totalSegments}");
    }
}
