using DacInterop;
using Xunit;
using Xunit.Abstractions;

namespace DacTests;

/// <summary>
/// Systematic tests for ISOSDacInterface4:
///   GetClrNotification
///
/// Each method is tested with:
///   1. Valid inputs (reasonable buffer sizes)
///   2. Zero/null buffer (should return needed count or error, not crash)
///   3. Negative/zero count (should return error or needed count, not crash)
///   4. Large count (should not crash)
/// </summary>
public class ISOSDacInterface4Tests : DacTestBase
{
    public ISOSDacInterface4Tests(DacTestFixture fixture, ITestOutputHelper output)
        : base(fixture, output) { }

    // ====================================================================
    // Helpers
    // ====================================================================

    /// <summary>
    /// Attempts to QI for ISOSDacInterface4. Returns null if not supported.
    /// </summary>
    private SosDac4? GetSosDac4()
    {
        IntPtr ptr = Fixture.Dac.QueryInterface(SosDac4.IID);
        return ptr != IntPtr.Zero ? new SosDac4(ptr) : null;
    }

    // ====================================================================
    // GetClrNotification
    // ====================================================================

    [Fact]
    public void GetClrNotification_NullBuffer_ZeroCount()
    {
        if (SkipIfUnavailable()) return;
        using var dac4 = GetSosDac4();
        if (dac4 is null) { Output?.WriteLine("ISOSDacInterface4 not supported — skipping"); return; }

        // Pass empty span with 0 count — should return S_OK/S_FALSE with needed count, not crash
        HResult hr = dac4.GetClrNotification(Span<ulong>.Empty, out int needed);
        Output?.WriteLine($"GetClrNotification(empty, 0): hr={hr}, needed={needed}");
        // Must not crash — any HRESULT is acceptable
    }

    [Fact]
    public void GetClrNotification_SmallBuffer()
    {
        if (SkipIfUnavailable()) return;
        using var dac4 = GetSosDac4();
        if (dac4 is null) { Output?.WriteLine("ISOSDacInterface4 not supported — skipping"); return; }

        // Pass a small buffer — should either fill it or return needed count
        Span<ulong> args = stackalloc ulong[1];
        HResult hr = dac4.GetClrNotification(args, out int needed);
        Output?.WriteLine($"GetClrNotification(buf[1]): hr={hr}, needed={needed}");
        if (hr.Succeeded && needed > 0)
        {
            Output?.WriteLine($"  args[0]=0x{args[0]:X}");
        }
    }

    [Fact]
    public void GetClrNotification_LargeBuffer()
    {
        if (SkipIfUnavailable()) return;
        using var dac4 = GetSosDac4();
        if (dac4 is null) { Output?.WriteLine("ISOSDacInterface4 not supported — skipping"); return; }

        // Pass a larger buffer to ensure it doesn't overflow
        Span<ulong> args = stackalloc ulong[64];
        HResult hr = dac4.GetClrNotification(args, out int needed);
        Output?.WriteLine($"GetClrNotification(buf[64]): hr={hr}, needed={needed}");
        if (hr.Succeeded && needed > 0)
        {
            for (int i = 0; i < Math.Min(needed, 64); i++)
            {
                Output?.WriteLine($"  args[{i}]=0x{args[i]:X}");
            }
        }
    }

    [Fact]
    public void GetClrNotification_QueryNeededCount()
    {
        if (SkipIfUnavailable()) return;
        using var dac4 = GetSosDac4();
        if (dac4 is null) { Output?.WriteLine("ISOSDacInterface4 not supported — skipping"); return; }

        // First query needed count, then allocate and call again
        HResult hr = dac4.GetClrNotification(Span<ulong>.Empty, out int needed);
        Output?.WriteLine($"GetClrNotification(query needed): hr={hr}, needed={needed}");

        if (hr.Succeeded && needed > 0)
        {
            Span<ulong> args = new ulong[needed];
            hr = dac4.GetClrNotification(args, out int needed2);
            Output?.WriteLine($"GetClrNotification(buf[{needed}]): hr={hr}, needed={needed2}");
            for (int i = 0; i < Math.Min(needed2, needed); i++)
            {
                Output?.WriteLine($"  args[{i}]=0x{args[i]:X}");
            }
        }
    }

    // ====================================================================
    // Interface availability
    // ====================================================================

    [Fact]
    public void ISOSDacInterface4_CanBeQueried()
    {
        if (SkipIfUnavailable()) return;
        using var dac4 = GetSosDac4();
        Output?.WriteLine(dac4 is not null
            ? "ISOSDacInterface4 is available"
            : "ISOSDacInterface4 is NOT available (QI returned E_NOINTERFACE)");
    }
}
