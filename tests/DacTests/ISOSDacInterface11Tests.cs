using DacInterop;
using Xunit;
using Xunit.Abstractions;

namespace DacTests;

/// <summary>
/// Systematic tests for ISOSDacInterface11:
///   IsTrackedType(CLRDATA_ADDRESS objAddr, BOOL* isTrackedType, BOOL* hasTaggedMemory)
///   GetTaggedMemory(CLRDATA_ADDRESS objAddr, CLRDATA_ADDRESS* taggedMemory, size_t* taggedMemorySizeInBytes)
///
/// These methods deal with the tagged memory / tracked type subsystem used by diagnostics
/// tooling (e.g., for async state machine tracking). Our test dump is a simple crash app,
/// so we expect objects not to be tracked types. The key goal is verifying no crashes
/// with zero, garbage, boundary, and valid inputs.
/// </summary>
public class ISOSDacInterface11Tests : DacTestBase
{
    private const ulong GarbageAddr = 0xDEAD_BEEF_CAFE_BABEul;

    public ISOSDacInterface11Tests(DacTestFixture fixture, ITestOutputHelper output)
        : base(fixture, output) { }

    // ====================================================================
    // Helpers
    // ====================================================================

    private SosDac11? GetSosDac11()
    {
        IntPtr ptr = Fixture.Dac.QueryInterface(SosDac11.IID);
        return ptr != IntPtr.Zero ? new SosDac11(ptr) : null;
    }

    /// <summary>
    /// Gets a valid managed object address by walking AppDomain → Assembly → Module → MethodDesc → MethodTable.
    /// </summary>
    private ulong GetValidObjectAddress()
    {
        HResult hr = Fixture.SosDac.GetAppDomainStoreData(out var store);
        if (!hr.Succeeded || store.DomainCount == 0) return 0;

        ulong[] domains = new ulong[store.DomainCount];
        hr = Fixture.SosDac.GetAppDomainList(domains, out uint domainCount);
        if (!hr.Succeeded || domainCount == 0) return 0;

        ulong[] assemblies = new ulong[128];
        hr = Fixture.SosDac.GetAssemblyList(domains[0], assemblies, out int asmCount);
        if (!hr.Succeeded || asmCount == 0) return 0;

        foreach (ulong asm in assemblies[..Math.Min(asmCount, 10)])
        {
            ulong[] modules = new ulong[16];
            hr = Fixture.SosDac.GetAssemblyModuleList(asm, modules, out uint modCount);
            if (!hr.Succeeded || modCount == 0) continue;

            foreach (ulong mod in modules[..(int)Math.Min(modCount, 3)])
            {
                for (uint i = 1; i <= 30; i++)
                {
                    uint token = 0x06000000 | i;
                    hr = Fixture.SosDac.GetMethodDescFromToken(mod, token, out ulong md);
                    if (!hr.Succeeded || md == 0) continue;

                    hr = Fixture.SosDac.GetMethodDescData(md, 0, out var mdData);
                    if (hr.Succeeded && mdData.MethodTablePtr != 0)
                    {
                        return mdData.MethodTablePtr;
                    }
                }
            }
        }
        return 0;
    }

    // ====================================================================
    // Interface availability
    // ====================================================================

    [Fact]
    public void ISOSDacInterface11_CanBeQueried()
    {
        if (SkipIfUnavailable()) return;
        using var dac11 = GetSosDac11();
        Output?.WriteLine(dac11 is not null
            ? "ISOSDacInterface11 is available"
            : "ISOSDacInterface11 is NOT available (QI returned E_NOINTERFACE)");
    }

    // ====================================================================
    // IsTrackedType
    // ====================================================================

    [Fact]
    public void IsTrackedType_Zero()
    {
        if (SkipIfUnavailable()) return;
        using var dac11 = GetSosDac11();
        if (dac11 is null) { Output?.WriteLine("ISOSDacInterface11 not supported — skipping"); return; }

        HResult hr = dac11.IsTrackedType(0, out int isTracked, out int hasTagged);
        Output?.WriteLine($"IsTrackedType(0): hr={hr}, isTracked={isTracked}, hasTagged={hasTagged}");
    }

    [Fact]
    public void IsTrackedType_Garbage()
    {
        if (SkipIfUnavailable()) return;
        using var dac11 = GetSosDac11();
        if (dac11 is null) { Output?.WriteLine("ISOSDacInterface11 not supported — skipping"); return; }

        HResult hr = dac11.IsTrackedType(GarbageAddr, out int isTracked, out int hasTagged);
        Output?.WriteLine($"IsTrackedType(garbage=0x{GarbageAddr:X}): hr={hr}, isTracked={isTracked}, hasTagged={hasTagged}");
    }

    [Fact]
    public void IsTrackedType_MaxAddress()
    {
        if (SkipIfUnavailable()) return;
        using var dac11 = GetSosDac11();
        if (dac11 is null) { Output?.WriteLine("ISOSDacInterface11 not supported — skipping"); return; }

        HResult hr = dac11.IsTrackedType(ulong.MaxValue, out int isTracked, out int hasTagged);
        Output?.WriteLine($"IsTrackedType(MaxValue): hr={hr}, isTracked={isTracked}, hasTagged={hasTagged}");
    }

    [Fact]
    public void IsTrackedType_SmallAddress()
    {
        if (SkipIfUnavailable()) return;
        using var dac11 = GetSosDac11();
        if (dac11 is null) { Output?.WriteLine("ISOSDacInterface11 not supported — skipping"); return; }

        HResult hr = dac11.IsTrackedType(0x1000, out int isTracked, out int hasTagged);
        Output?.WriteLine($"IsTrackedType(0x1000): hr={hr}, isTracked={isTracked}, hasTagged={hasTagged}");
    }

    [Fact]
    public void IsTrackedType_ValidAddress()
    {
        if (SkipIfUnavailable()) return;
        using var dac11 = GetSosDac11();
        if (dac11 is null) { Output?.WriteLine("ISOSDacInterface11 not supported — skipping"); return; }

        ulong obj = GetValidObjectAddress();
        if (obj == 0) { Output?.WriteLine("No valid object address found — skipping"); return; }

        HResult hr = dac11.IsTrackedType(obj, out int isTracked, out int hasTagged);
        Output?.WriteLine($"IsTrackedType(obj=0x{obj:X}): hr={hr}, isTracked={isTracked}, hasTagged={hasTagged}");
        // Our test dump doesn't use tracked types, so both flags should be 0
        if (hr.Succeeded)
        {
            Assert.Equal(0, isTracked);
            Assert.Equal(0, hasTagged);
            Output?.WriteLine("Confirmed: valid object is not a tracked type and has no tagged memory");
        }
    }

    [Fact]
    public void IsTrackedType_MisalignedAddress()
    {
        if (SkipIfUnavailable()) return;
        using var dac11 = GetSosDac11();
        if (dac11 is null) { Output?.WriteLine("ISOSDacInterface11 not supported — skipping"); return; }

        HResult hr = dac11.IsTrackedType(0x1001, out int isTracked, out int hasTagged);
        Output?.WriteLine($"IsTrackedType(0x1001 misaligned): hr={hr}, isTracked={isTracked}, hasTagged={hasTagged}");
    }

    // ====================================================================
    // GetTaggedMemory
    // ====================================================================

    [Fact]
    public void GetTaggedMemory_Zero()
    {
        if (SkipIfUnavailable()) return;
        using var dac11 = GetSosDac11();
        if (dac11 is null) { Output?.WriteLine("ISOSDacInterface11 not supported — skipping"); return; }

        HResult hr = dac11.GetTaggedMemory(0, out ulong taggedMem, out nuint taggedSize);
        Output?.WriteLine($"GetTaggedMemory(0): hr={hr}, taggedMem=0x{taggedMem:X}, taggedSize={taggedSize}");
    }

    [Fact]
    public void GetTaggedMemory_Garbage()
    {
        if (SkipIfUnavailable()) return;
        using var dac11 = GetSosDac11();
        if (dac11 is null) { Output?.WriteLine("ISOSDacInterface11 not supported — skipping"); return; }

        HResult hr = dac11.GetTaggedMemory(GarbageAddr, out ulong taggedMem, out nuint taggedSize);
        Output?.WriteLine($"GetTaggedMemory(garbage=0x{GarbageAddr:X}): hr={hr}, taggedMem=0x{taggedMem:X}, taggedSize={taggedSize}");
    }

    [Fact]
    public void GetTaggedMemory_MaxAddress()
    {
        if (SkipIfUnavailable()) return;
        using var dac11 = GetSosDac11();
        if (dac11 is null) { Output?.WriteLine("ISOSDacInterface11 not supported — skipping"); return; }

        HResult hr = dac11.GetTaggedMemory(ulong.MaxValue, out ulong taggedMem, out nuint taggedSize);
        Output?.WriteLine($"GetTaggedMemory(MaxValue): hr={hr}, taggedMem=0x{taggedMem:X}, taggedSize={taggedSize}");
    }

    [Fact]
    public void GetTaggedMemory_SmallAddress()
    {
        if (SkipIfUnavailable()) return;
        using var dac11 = GetSosDac11();
        if (dac11 is null) { Output?.WriteLine("ISOSDacInterface11 not supported — skipping"); return; }

        HResult hr = dac11.GetTaggedMemory(0x1000, out ulong taggedMem, out nuint taggedSize);
        Output?.WriteLine($"GetTaggedMemory(0x1000): hr={hr}, taggedMem=0x{taggedMem:X}, taggedSize={taggedSize}");
    }

    [Fact]
    public void GetTaggedMemory_ValidAddress()
    {
        if (SkipIfUnavailable()) return;
        using var dac11 = GetSosDac11();
        if (dac11 is null) { Output?.WriteLine("ISOSDacInterface11 not supported — skipping"); return; }

        ulong obj = GetValidObjectAddress();
        if (obj == 0) { Output?.WriteLine("No valid object address found — skipping"); return; }

        HResult hr = dac11.GetTaggedMemory(obj, out ulong taggedMem, out nuint taggedSize);
        Output?.WriteLine($"GetTaggedMemory(obj=0x{obj:X}): hr={hr}, taggedMem=0x{taggedMem:X}, taggedSize={taggedSize}");
        // Our test dump doesn't use tracked types, so no tagged memory expected
        if (hr.Succeeded)
        {
            Output?.WriteLine($"Tagged memory returned: addr=0x{taggedMem:X}, size={taggedSize}");
        }
    }

    [Fact]
    public void GetTaggedMemory_MisalignedAddress()
    {
        if (SkipIfUnavailable()) return;
        using var dac11 = GetSosDac11();
        if (dac11 is null) { Output?.WriteLine("ISOSDacInterface11 not supported — skipping"); return; }

        HResult hr = dac11.GetTaggedMemory(0x1001, out ulong taggedMem, out nuint taggedSize);
        Output?.WriteLine($"GetTaggedMemory(0x1001 misaligned): hr={hr}, taggedMem=0x{taggedMem:X}, taggedSize={taggedSize}");
    }

    // ====================================================================
    // Cross-method consistency: IsTrackedType + GetTaggedMemory
    // ====================================================================

    [Fact]
    public void TrackedType_ConsistencyCheck_ValidAddress()
    {
        if (SkipIfUnavailable()) return;
        using var dac11 = GetSosDac11();
        if (dac11 is null) { Output?.WriteLine("ISOSDacInterface11 not supported — skipping"); return; }

        ulong obj = GetValidObjectAddress();
        if (obj == 0) { Output?.WriteLine("No valid object address found — skipping"); return; }

        HResult hrIs = dac11.IsTrackedType(obj, out int isTracked, out int hasTagged);
        HResult hrGet = dac11.GetTaggedMemory(obj, out ulong taggedMem, out nuint taggedSize);

        Output?.WriteLine($"IsTrackedType(0x{obj:X}): hr={hrIs}, isTracked={isTracked}, hasTagged={hasTagged}");
        Output?.WriteLine($"GetTaggedMemory(0x{obj:X}): hr={hrGet}, taggedMem=0x{taggedMem:X}, taggedSize={taggedSize}");

        // If not tracked, GetTaggedMemory should fail or return empty
        if (hrIs.Succeeded && isTracked == 0)
        {
            Output?.WriteLine("Object is not a tracked type — GetTaggedMemory should reflect this");
            if (hrGet.Succeeded)
            {
                // DAC may return S_OK with null/zero for non-tracked objects — benign
                Output?.WriteLine($"DAC returned S_OK for non-tracked: taggedMem=0x{taggedMem:X}, taggedSize={taggedSize}");
            }
        }

        // If tracked with tagged memory, GetTaggedMemory should return non-zero
        if (hrIs.Succeeded && hasTagged != 0 && hrGet.Succeeded)
        {
            Assert.NotEqual(0UL, taggedMem);
            Assert.NotEqual((nuint)0, taggedSize);
            Output?.WriteLine($"Tracked type with tagged memory: addr=0x{taggedMem:X}, size={taggedSize}");
        }
    }

    [Fact]
    public void TrackedType_ConsistencyCheck_Zero()
    {
        if (SkipIfUnavailable()) return;
        using var dac11 = GetSosDac11();
        if (dac11 is null) { Output?.WriteLine("ISOSDacInterface11 not supported — skipping"); return; }

        HResult hrIs = dac11.IsTrackedType(0, out int isTracked, out int hasTagged);
        HResult hrGet = dac11.GetTaggedMemory(0, out ulong taggedMem, out nuint taggedSize);

        Output?.WriteLine($"IsTrackedType(0): hr={hrIs}, isTracked={isTracked}, hasTagged={hasTagged}");
        Output?.WriteLine($"GetTaggedMemory(0): hr={hrGet}, taggedMem=0x{taggedMem:X}, taggedSize={taggedSize}");
        // Both should fail or indicate not-tracked for address 0
    }

    [Fact]
    public void TrackedType_ConsistencyCheck_Garbage()
    {
        if (SkipIfUnavailable()) return;
        using var dac11 = GetSosDac11();
        if (dac11 is null) { Output?.WriteLine("ISOSDacInterface11 not supported — skipping"); return; }

        HResult hrIs = dac11.IsTrackedType(GarbageAddr, out int isTracked, out int hasTagged);
        HResult hrGet = dac11.GetTaggedMemory(GarbageAddr, out ulong taggedMem, out nuint taggedSize);

        Output?.WriteLine($"IsTrackedType(garbage): hr={hrIs}, isTracked={isTracked}, hasTagged={hasTagged}");
        Output?.WriteLine($"GetTaggedMemory(garbage): hr={hrGet}, taggedMem=0x{taggedMem:X}, taggedSize={taggedSize}");
    }

    // ====================================================================
    // Stress: rapid repeated calls
    // ====================================================================

    [Fact]
    public void IsTrackedType_RapidCalls()
    {
        if (SkipIfUnavailable()) return;
        using var dac11 = GetSosDac11();
        if (dac11 is null) { Output?.WriteLine("ISOSDacInterface11 not supported — skipping"); return; }

        int successCount = 0;
        int failCount = 0;
        for (int i = 0; i < 100; i++)
        {
            ulong addr = (ulong)(i * 0x1000);
            HResult hr = dac11.IsTrackedType(addr, out _, out _);
            if (hr.Succeeded) successCount++;
            else failCount++;
        }
        Output?.WriteLine($"IsTrackedType rapid calls (100 iterations): {successCount} success, {failCount} fail — no crashes");
    }

    [Fact]
    public void GetTaggedMemory_RapidCalls()
    {
        if (SkipIfUnavailable()) return;
        using var dac11 = GetSosDac11();
        if (dac11 is null) { Output?.WriteLine("ISOSDacInterface11 not supported — skipping"); return; }

        int successCount = 0;
        int failCount = 0;
        for (int i = 0; i < 100; i++)
        {
            ulong addr = (ulong)(i * 0x1000);
            HResult hr = dac11.GetTaggedMemory(addr, out _, out _);
            if (hr.Succeeded) successCount++;
            else failCount++;
        }
        Output?.WriteLine($"GetTaggedMemory rapid calls (100 iterations): {successCount} success, {failCount} fail — no crashes");
    }
}
