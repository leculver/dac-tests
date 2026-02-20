using DacInterop;
using Xunit;
using Xunit.Abstractions;

namespace DacTests;

/// <summary>
/// Systematic tests for ISOSDacInterface16:
///   GetGCDynamicAdaptationMode(int* pDynamicAdaptationMode)
///
/// UUID: 4ba12ff8-daac-4e43-ac56-98cf8d5c595d
/// Defined in: runtime/src/coreclr/inc/sospriv.idl
///
/// This interface has a single method that returns the GC's dynamic adaptation mode
/// (DATAS — Dynamic Adaptation To Application Sizes). The value comes from
/// g_gcDacGlobals->dynamic_adaptation_mode. When DATAS is not enabled, the DAC
/// returns -1 with S_FALSE. When enabled, it returns the mode value with S_OK.
///
/// No address inputs — the focus is verifying correct return values, consistency,
/// and that repeated/stress calls don't crash.
/// </summary>
public class ISOSDacInterface16Tests : DacTestBase
{
    public ISOSDacInterface16Tests(DacTestFixture fixture, ITestOutputHelper output)
        : base(fixture, output) { }

    // ====================================================================
    // Helpers
    // ====================================================================

    private SosDac16? GetSosDac16()
    {
        IntPtr ptr = Fixture.Dac.QueryInterface(SosDac16.IID);
        return ptr != IntPtr.Zero ? new SosDac16(ptr) : null;
    }

    // ====================================================================
    // Interface availability
    // ====================================================================

    [Fact]
    public void ISOSDacInterface16_CanBeQueried()
    {
        if (SkipIfUnavailable()) return;
        using var dac16 = GetSosDac16();
        Output?.WriteLine(dac16 is not null
            ? "ISOSDacInterface16 is available"
            : "ISOSDacInterface16 is NOT available (QI returned E_NOINTERFACE)");
    }

    // ====================================================================
    // GetGCDynamicAdaptationMode — basic call
    // ====================================================================

    [Fact]
    public void GetGCDynamicAdaptationMode_ReturnsSuccessOrSFalse()
    {
        if (SkipIfUnavailable()) return;
        using var dac16 = GetSosDac16();
        if (dac16 is null) { Output?.WriteLine("ISOSDacInterface16 not supported — skipping"); return; }

        HResult hr = dac16.GetGCDynamicAdaptationMode(out int mode);
        Output?.WriteLine($"GetGCDynamicAdaptationMode: hr=0x{hr.Value:X8}, mode={mode}");

        // The DAC returns S_OK (DATAS enabled) or S_FALSE (DATAS not enabled, mode=-1)
        Assert.True(hr.Value == 0 || hr.Value == 1,
            $"Expected S_OK (0x0) or S_FALSE (0x1), got hr=0x{hr.Value:X8}");

        if (hr.Value == 1) // S_FALSE
        {
            Assert.Equal(-1, mode);
            Output?.WriteLine("DATAS not enabled — mode is -1 (S_FALSE)");
        }
        else
        {
            // When DATAS is enabled, mode should be a non-negative value
            Assert.True(mode >= 0, $"Expected non-negative mode when S_OK, got {mode}");
            Output?.WriteLine($"DATAS enabled — dynamic adaptation mode = {mode}");
        }
    }

    // ====================================================================
    // Consistency: repeated calls should return the same values
    // ====================================================================

    [Fact]
    public void GetGCDynamicAdaptationMode_ConsistentAcrossCalls()
    {
        if (SkipIfUnavailable()) return;
        using var dac16 = GetSosDac16();
        if (dac16 is null) { Output?.WriteLine("ISOSDacInterface16 not supported — skipping"); return; }

        HResult hr1 = dac16.GetGCDynamicAdaptationMode(out int mode1);
        HResult hr2 = dac16.GetGCDynamicAdaptationMode(out int mode2);

        Output?.WriteLine($"Call 1: hr=0x{hr1.Value:X8}, mode={mode1}");
        Output?.WriteLine($"Call 2: hr=0x{hr2.Value:X8}, mode={mode2}");

        // Reading from a static dump — values should be identical
        Assert.Equal(hr1.Value, hr2.Value);
        Assert.Equal(mode1, mode2);
        Output?.WriteLine("Confirmed: values are consistent across repeated calls");
    }

    // ====================================================================
    // After Flush — values should remain stable
    // ====================================================================

    [Fact]
    public void GetGCDynamicAdaptationMode_AfterFlush()
    {
        if (SkipIfUnavailable()) return;
        using var dac16 = GetSosDac16();
        if (dac16 is null) { Output?.WriteLine("ISOSDacInterface16 not supported — skipping"); return; }

        HResult hr1 = dac16.GetGCDynamicAdaptationMode(out int mode1);
        Output?.WriteLine($"Before Flush: hr=0x{hr1.Value:X8}, mode={mode1}");

        Fixture.Process.Flush();
        Output?.WriteLine("Flush() called");

        HResult hr2 = dac16.GetGCDynamicAdaptationMode(out int mode2);
        Output?.WriteLine($"After Flush: hr=0x{hr2.Value:X8}, mode={mode2}");

        // Values should be identical since we're reading from the same dump
        Assert.Equal(hr1.Value, hr2.Value);
        Assert.Equal(mode1, mode2);
        Output?.WriteLine("Confirmed: values are consistent before and after Flush()");
    }

    // ====================================================================
    // Cross-interface: compare with GetGCHeapData
    // ====================================================================

    [Fact]
    public void GetGCDynamicAdaptationMode_CrossInterfaceWithGCHeapData()
    {
        if (SkipIfUnavailable()) return;
        using var dac16 = GetSosDac16();
        if (dac16 is null) { Output?.WriteLine("ISOSDacInterface16 not supported — skipping"); return; }

        HResult hr16 = dac16.GetGCDynamicAdaptationMode(out int mode);
        HResult hrHeap = Fixture.SosDac.GetGCHeapData(out var heapData);

        Output?.WriteLine($"ISOSDacInterface16: hr=0x{hr16.Value:X8}, mode={mode}");
        Output?.WriteLine($"GetGCHeapData: hr=0x{hrHeap.Value:X8}, heapCount={heapData.HeapCount}, isServerMode={heapData.IsServerMode}");

        // Both should succeed without crashing. The dynamic adaptation mode is a GC-level
        // setting not directly exposed through GetGCHeapData, but calling both in sequence
        // should not cause issues.
        if (hr16.Succeeded && hrHeap.Succeeded)
        {
            Output?.WriteLine("Both ISOSDacInterface16 and GetGCHeapData return successfully — no cross-interface issues");
        }
    }

    // ====================================================================
    // Stress: rapid repeated calls
    // ====================================================================

    [Fact]
    public void GetGCDynamicAdaptationMode_RapidCalls()
    {
        if (SkipIfUnavailable()) return;
        using var dac16 = GetSosDac16();
        if (dac16 is null) { Output?.WriteLine("ISOSDacInterface16 not supported — skipping"); return; }

        int firstMode = 0;
        int firstHr = 0;
        bool firstSet = false;
        bool inconsistency = false;

        for (int i = 0; i < 100; i++)
        {
            HResult hr = dac16.GetGCDynamicAdaptationMode(out int mode);
            if (!firstSet)
            {
                firstMode = mode;
                firstHr = hr.Value;
                firstSet = true;
            }
            else if (mode != firstMode || hr.Value != firstHr)
            {
                inconsistency = true;
            }
        }

        Output?.WriteLine($"GetGCDynamicAdaptationMode rapid calls (100 iterations): hr=0x{firstHr:X8}, mode={firstMode} — no crashes");
        Assert.False(inconsistency, "Values should be consistent when reading from a static dump");
        Output?.WriteLine("All 100 calls returned consistent values");
    }
}
