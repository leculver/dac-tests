using DacInterop;
using Xunit;
using Xunit.Abstractions;

namespace DacTests;

/// <summary>
/// Systematic tests for ISOSDacInterface12:
///   GetGlobalAllocationContext(CLRDATA_ADDRESS* allocPtr, CLRDATA_ADDRESS* allocLimit)
///
/// This interface has a single method that returns the global GC allocation context
/// (the bump allocator pointer and limit used by the runtime for fast object allocation).
/// It takes no address inputs, so the main focus is verifying correct return values,
/// consistency, and that repeated/stress calls don't crash.
///
/// UUID: 1b93bacc-8ca4-432d-943a-3e6e7ec0b0a3
/// Defined in: runtime/src/coreclr/inc/sospriv.idl
/// </summary>
public class ISOSDacInterface12Tests : DacTestBase
{
    public ISOSDacInterface12Tests(DacTestFixture fixture, ITestOutputHelper output)
        : base(fixture, output) { }

    // ====================================================================
    // Helpers
    // ====================================================================

    private SosDac12? GetSosDac12()
    {
        IntPtr ptr = Fixture.Dac.QueryInterface(SosDac12.IID);
        return ptr != IntPtr.Zero ? new SosDac12(ptr) : null;
    }

    // ====================================================================
    // Interface availability
    // ====================================================================

    [Fact]
    public void ISOSDacInterface12_CanBeQueried()
    {
        if (SkipIfUnavailable()) return;
        using var dac12 = GetSosDac12();
        Output?.WriteLine(dac12 is not null
            ? "ISOSDacInterface12 is available"
            : "ISOSDacInterface12 is NOT available (QI returned E_NOINTERFACE)");
    }

    // ====================================================================
    // GetGlobalAllocationContext — basic call
    // ====================================================================

    [Fact]
    public void GetGlobalAllocationContext_ReturnsSuccess()
    {
        if (SkipIfUnavailable()) return;
        using var dac12 = GetSosDac12();
        if (dac12 is null) { Output?.WriteLine("ISOSDacInterface12 not supported — skipping"); return; }

        HResult hr = dac12.GetGlobalAllocationContext(out ulong allocPtr, out ulong allocLimit);
        Output?.WriteLine($"GetGlobalAllocationContext: hr={hr}, allocPtr=0x{allocPtr:X}, allocLimit=0x{allocLimit:X}");

        // The DAC should be able to read the global alloc context from a valid dump
        Assert.True(hr.Succeeded, $"Expected S_OK, got hr=0x{hr.Value:X8}");
    }

    [Fact]
    public void GetGlobalAllocationContext_AllocLimitGEAllocPtr()
    {
        if (SkipIfUnavailable()) return;
        using var dac12 = GetSosDac12();
        if (dac12 is null) { Output?.WriteLine("ISOSDacInterface12 not supported — skipping"); return; }

        HResult hr = dac12.GetGlobalAllocationContext(out ulong allocPtr, out ulong allocLimit);
        if (!hr.Succeeded) { Output?.WriteLine($"GetGlobalAllocationContext failed: hr={hr} — skipping validation"); return; }

        Output?.WriteLine($"allocPtr=0x{allocPtr:X}, allocLimit=0x{allocLimit:X}");

        // Both zero is valid (no active allocation context, e.g. at dump time)
        if (allocPtr == 0 && allocLimit == 0)
        {
            Output?.WriteLine("Both allocPtr and allocLimit are zero — no active allocation context (expected for a crashed process)");
            return;
        }

        // If non-zero, allocLimit should be >= allocPtr (limit is the end of the bump region)
        if (allocPtr != 0 && allocLimit != 0)
        {
            Assert.True(allocLimit >= allocPtr,
                $"Expected allocLimit (0x{allocLimit:X}) >= allocPtr (0x{allocPtr:X})");
            Output?.WriteLine($"Allocation context range: 0x{allocPtr:X} - 0x{allocLimit:X} ({allocLimit - allocPtr} bytes remaining)");
        }
    }

    // ====================================================================
    // Consistency: repeated calls should return the same values
    // ====================================================================

    [Fact]
    public void GetGlobalAllocationContext_ConsistentAcrossCalls()
    {
        if (SkipIfUnavailable()) return;
        using var dac12 = GetSosDac12();
        if (dac12 is null) { Output?.WriteLine("ISOSDacInterface12 not supported — skipping"); return; }

        HResult hr1 = dac12.GetGlobalAllocationContext(out ulong ptr1, out ulong limit1);
        HResult hr2 = dac12.GetGlobalAllocationContext(out ulong ptr2, out ulong limit2);

        Output?.WriteLine($"Call 1: hr={hr1}, allocPtr=0x{ptr1:X}, allocLimit=0x{limit1:X}");
        Output?.WriteLine($"Call 2: hr={hr2}, allocPtr=0x{ptr2:X}, allocLimit=0x{limit2:X}");

        // Reading from a static dump — values should be identical
        Assert.Equal(hr1.Value, hr2.Value);
        if (hr1.Succeeded && hr2.Succeeded)
        {
            Assert.Equal(ptr1, ptr2);
            Assert.Equal(limit1, limit2);
            Output?.WriteLine("Confirmed: values are consistent across repeated calls");
        }
    }

    // ====================================================================
    // Cross-interface consistency with GetGCHeapData
    // ====================================================================

    [Fact]
    public void GetGlobalAllocationContext_ConsistentWithGCHeapData()
    {
        if (SkipIfUnavailable()) return;
        using var dac12 = GetSosDac12();
        if (dac12 is null) { Output?.WriteLine("ISOSDacInterface12 not supported — skipping"); return; }

        HResult hr12 = dac12.GetGlobalAllocationContext(out ulong allocPtr, out ulong allocLimit);
        HResult hrHeap = Fixture.SosDac.GetGCHeapData(out var heapData);

        Output?.WriteLine($"ISOSDacInterface12: hr={hr12}, allocPtr=0x{allocPtr:X}, allocLimit=0x{allocLimit:X}");
        Output?.WriteLine($"GetGCHeapData: hr={hrHeap}, heapCount={heapData.HeapCount}, isServerMode={heapData.IsServerMode}");

        // Just verifying both calls succeed and don't crash — the alloc context
        // is a runtime-internal detail not directly exposed through GetGCHeapData,
        // but calling both in sequence should not cause issues.
        if (hr12.Succeeded && hrHeap.Succeeded)
        {
            Output?.WriteLine("Both ISOSDacInterface12 and GetGCHeapData return successfully — no cross-interface issues");
        }
    }

    // ====================================================================
    // Stress: rapid repeated calls
    // ====================================================================

    [Fact]
    public void GetGlobalAllocationContext_RapidCalls()
    {
        if (SkipIfUnavailable()) return;
        using var dac12 = GetSosDac12();
        if (dac12 is null) { Output?.WriteLine("ISOSDacInterface12 not supported — skipping"); return; }

        int successCount = 0;
        int failCount = 0;
        ulong firstPtr = 0, firstLimit = 0;
        bool firstSet = false;
        bool inconsistency = false;

        for (int i = 0; i < 100; i++)
        {
            HResult hr = dac12.GetGlobalAllocationContext(out ulong ptr, out ulong limit);
            if (hr.Succeeded)
            {
                successCount++;
                if (!firstSet)
                {
                    firstPtr = ptr;
                    firstLimit = limit;
                    firstSet = true;
                }
                else if (ptr != firstPtr || limit != firstLimit)
                {
                    inconsistency = true;
                }
            }
            else
            {
                failCount++;
            }
        }

        Output?.WriteLine($"GetGlobalAllocationContext rapid calls (100 iterations): {successCount} success, {failCount} fail — no crashes");
        if (inconsistency)
            Output?.WriteLine("WARNING: inconsistent values detected across rapid calls");
        else if (firstSet)
            Output?.WriteLine($"All calls returned consistent values: allocPtr=0x{firstPtr:X}, allocLimit=0x{firstLimit:X}");

        Assert.False(inconsistency, "Values should be consistent when reading from a static dump");
    }

    // ====================================================================
    // Interface QI after Flush
    // ====================================================================

    [Fact]
    public void GetGlobalAllocationContext_AfterFlush()
    {
        if (SkipIfUnavailable()) return;
        using var dac12 = GetSosDac12();
        if (dac12 is null) { Output?.WriteLine("ISOSDacInterface12 not supported — skipping"); return; }

        // Call before flush
        HResult hr1 = dac12.GetGlobalAllocationContext(out ulong ptr1, out ulong limit1);
        Output?.WriteLine($"Before Flush: hr={hr1}, allocPtr=0x{ptr1:X}, allocLimit=0x{limit1:X}");

        // Flush the DAC's internal caches
        Fixture.Process.Flush();
        Output?.WriteLine("Flush() called");

        // Call after flush — should still work
        HResult hr2 = dac12.GetGlobalAllocationContext(out ulong ptr2, out ulong limit2);
        Output?.WriteLine($"After Flush: hr={hr2}, allocPtr=0x{ptr2:X}, allocLimit=0x{limit2:X}");

        // Values should be identical since we're reading from the same dump
        if (hr1.Succeeded && hr2.Succeeded)
        {
            Assert.Equal(ptr1, ptr2);
            Assert.Equal(limit1, limit2);
            Output?.WriteLine("Confirmed: values are consistent before and after Flush()");
        }
    }
}
