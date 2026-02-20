using DacInterop;
using Xunit;
using Xunit.Abstractions;

namespace DacTests;

/// <summary>
/// Systematic tests for ISOSDacInterface3:
///   GetGCInterestingInfoData, GetGCInterestingInfoStaticData, GetGCGlobalMechanisms
///
/// Each method is tested with:
///   1. Valid inputs (obtained by walking real GC heap data from the dump)
///   2. Zero/null address (should return E_INVALIDARG or E_FAIL, not crash)
///   3. Garbage address (should return error, not crash)
/// </summary>
public class ISOSDacInterface3Tests : DacTestBase
{
    private const ulong GarbageAddr = 0xDEAD_BEEF_CAFE_BABEul;

    public ISOSDacInterface3Tests(DacTestFixture fixture, ITestOutputHelper output)
        : base(fixture, output) { }

    // ====================================================================
    // Helpers
    // ====================================================================

    /// <summary>
    /// Attempts to QI for ISOSDacInterface3. Returns null if not supported.
    /// </summary>
    private SosDac3? GetSosDac3()
    {
        IntPtr ptr = Fixture.Dac.QueryInterface(SosDac3.IID);
        return ptr != IntPtr.Zero ? new SosDac3(ptr) : null;
    }

    /// <summary>
    /// Gets a valid GC heap address for use with GetGCInterestingInfoData.
    /// For server GC, returns a heap address from GetGCHeapList.
    /// For workstation GC, returns 0 (no per-heap address needed).
    /// </summary>
    private ulong GetFirstGCHeapAddr()
    {
        HResult hr = Fixture.SosDac.GetGCHeapData(out var heapData);
        if (!hr.Succeeded) return 0;

        if (heapData.IsServerMode != 0 && heapData.HeapCount > 0)
        {
            Span<ulong> heaps = stackalloc ulong[(int)heapData.HeapCount];
            hr = Fixture.SosDac.GetGCHeapList(heaps, out uint needed);
            if (hr.Succeeded && needed > 0)
                return heaps[0];
        }

        return 0;
    }

    // ====================================================================
    // GetGCInterestingInfoData
    // ====================================================================

    [Fact]
    public void GetGCInterestingInfoData_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;
        using var dac3 = GetSosDac3();
        if (dac3 is null) { Output?.WriteLine("ISOSDacInterface3 not supported — skipping"); return; }

        HResult hr = dac3.GetGCInterestingInfoData(0, out _);
        Output?.WriteLine($"GetGCInterestingInfoData(0): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void GetGCInterestingInfoData_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;
        using var dac3 = GetSosDac3();
        if (dac3 is null) { Output?.WriteLine("ISOSDacInterface3 not supported — skipping"); return; }

        HResult hr = dac3.GetGCInterestingInfoData(GarbageAddr, out _);
        Output?.WriteLine($"GetGCInterestingInfoData(garbage): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void GetGCInterestingInfoData_ValidHeapAddr()
    {
        if (SkipIfUnavailable()) return;
        using var dac3 = GetSosDac3();
        if (dac3 is null) { Output?.WriteLine("ISOSDacInterface3 not supported — skipping"); return; }

        ulong heapAddr = GetFirstGCHeapAddr();
        if (heapAddr == 0)
        {
            Output?.WriteLine("No server GC heap address available (workstation GC?) — skipping per-heap test");
            return;
        }

        HResult hr = dac3.GetGCInterestingInfoData(heapAddr, out var data);
        Output?.WriteLine($"GetGCInterestingInfoData(0x{heapAddr:X}): hr={hr}");
        if (hr.Succeeded)
        {
            unsafe
            {
                Output?.WriteLine($"  InterestingDataPoints[0]={data.InterestingDataPoints[0]}");
                Output?.WriteLine($"  CompactReasons[0]={data.CompactReasons[0]}");
                Output?.WriteLine($"  ExpandMechanisms[0]={data.ExpandMechanisms[0]}");
                Output?.WriteLine($"  BitMechanisms[0]={data.BitMechanisms[0]}");
                Output?.WriteLine($"  GlobalMechanisms[0]={data.GlobalMechanisms[0]}");
            }
        }
    }

    // ====================================================================
    // GetGCInterestingInfoStaticData
    // ====================================================================

    [Fact]
    public void GetGCInterestingInfoStaticData_ReturnsOrFails()
    {
        if (SkipIfUnavailable()) return;
        using var dac3 = GetSosDac3();
        if (dac3 is null) { Output?.WriteLine("ISOSDacInterface3 not supported — skipping"); return; }

        HResult hr = dac3.GetGCInterestingInfoStaticData(out var data);
        Output?.WriteLine($"GetGCInterestingInfoStaticData(): hr={hr}");
        if (hr.Succeeded)
        {
            unsafe
            {
                Output?.WriteLine($"  InterestingDataPoints[0]={data.InterestingDataPoints[0]}");
                Output?.WriteLine($"  CompactReasons[0]={data.CompactReasons[0]}");
                Output?.WriteLine($"  ExpandMechanisms[0]={data.ExpandMechanisms[0]}");
                Output?.WriteLine($"  BitMechanisms[0]={data.BitMechanisms[0]}");
                Output?.WriteLine($"  GlobalMechanisms[0]={data.GlobalMechanisms[0]}");
            }
        }
    }

    // ====================================================================
    // GetGCGlobalMechanisms
    // ====================================================================

    [Fact]
    public void GetGCGlobalMechanisms_ReturnsOrFails()
    {
        if (SkipIfUnavailable()) return;
        using var dac3 = GetSosDac3();
        if (dac3 is null) { Output?.WriteLine("ISOSDacInterface3 not supported — skipping"); return; }

        nuint[] globalMechanisms = new nuint[SosDac3.MaxGlobalGcMechanismsCount];
        HResult hr = dac3.GetGCGlobalMechanisms(globalMechanisms);
        Output?.WriteLine($"GetGCGlobalMechanisms(): hr={hr}");
        for (int i = 0; i < globalMechanisms.Length; i++)
            Output?.WriteLine($"  [{i}] = 0x{globalMechanisms[i]:X}");
        // Should return S_OK or an error code, but must not crash or hang
    }

    // ====================================================================
    // Interface availability
    // ====================================================================

    [Fact]
    public void ISOSDacInterface3_CanBeQueried()
    {
        if (SkipIfUnavailable()) return;
        using var dac3 = GetSosDac3();
        Output?.WriteLine(dac3 is not null
            ? "ISOSDacInterface3 is available"
            : "ISOSDacInterface3 is NOT available (QI returned E_NOINTERFACE)");
    }
}
