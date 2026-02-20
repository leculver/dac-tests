using DacInterop;
using Xunit;
using Xunit.Abstractions;

namespace DacTests;

/// <summary>
/// Systematic tests for ISOSDacInterface9:
///   GetBreakingChangeVersion(int *pVersion)
///
/// This interface has a single method that returns the DAC's breaking change version.
/// It takes no address inputs — only an output pointer. We test:
///   - Interface availability via QI
///   - Valid call returning a version number
///   - Multiple calls for consistency
/// </summary>
public class ISOSDacInterface9Tests : DacTestBase
{
    public ISOSDacInterface9Tests(DacTestFixture fixture, ITestOutputHelper output)
        : base(fixture, output) { }

    // ====================================================================
    // Helpers
    // ====================================================================

    private SosDac9? GetSosDac9()
    {
        IntPtr ptr = Fixture.Dac.QueryInterface(SosDac9.IID);
        return ptr != IntPtr.Zero ? new SosDac9(ptr) : null;
    }

    // ====================================================================
    // Interface availability
    // ====================================================================

    [Fact]
    public void ISOSDacInterface9_CanBeQueried()
    {
        if (SkipIfUnavailable()) return;
        using var dac9 = GetSosDac9();
        Output?.WriteLine(dac9 is not null
            ? "ISOSDacInterface9 is available"
            : "ISOSDacInterface9 is NOT available (QI returned E_NOINTERFACE)");
    }

    // ====================================================================
    // GetBreakingChangeVersion
    // ====================================================================

    [Fact]
    public void GetBreakingChangeVersion_Valid()
    {
        if (SkipIfUnavailable()) return;
        using var dac9 = GetSosDac9();
        if (dac9 is null) { Output?.WriteLine("ISOSDacInterface9 not supported — skipping"); return; }

        HResult hr = dac9.GetBreakingChangeVersion(out int version);
        Output?.WriteLine($"GetBreakingChangeVersion: hr={hr}, version={version}");
        Assert.True(hr.Succeeded, $"GetBreakingChangeVersion failed: {hr}");
        // The breaking change version should be a non-negative integer
        Assert.True(version >= 0, $"Expected non-negative version, got {version}");
    }

    [Fact]
    public void GetBreakingChangeVersion_ReturnsConsistentValue()
    {
        if (SkipIfUnavailable()) return;
        using var dac9 = GetSosDac9();
        if (dac9 is null) { Output?.WriteLine("ISOSDacInterface9 not supported — skipping"); return; }

        HResult hr1 = dac9.GetBreakingChangeVersion(out int version1);
        HResult hr2 = dac9.GetBreakingChangeVersion(out int version2);
        Output?.WriteLine($"Call 1: hr={hr1}, version={version1}");
        Output?.WriteLine($"Call 2: hr={hr2}, version={version2}");

        if (hr1.Succeeded && hr2.Succeeded)
        {
            Assert.Equal(version1, version2);
            Output?.WriteLine($"Breaking change version is consistently {version1}");
        }
    }

    [Fact]
    public void GetBreakingChangeVersion_MultipleCallsNoCrash()
    {
        if (SkipIfUnavailable()) return;
        using var dac9 = GetSosDac9();
        if (dac9 is null) { Output?.WriteLine("ISOSDacInterface9 not supported — skipping"); return; }

        // Call multiple times in quick succession — should never crash
        for (int i = 0; i < 10; i++)
        {
            HResult hr = dac9.GetBreakingChangeVersion(out int version);
            if (i == 0 || i == 9)
                Output?.WriteLine($"Call {i}: hr={hr}, version={version}");
        }
        Output?.WriteLine("10 calls completed without crash");
    }
}
