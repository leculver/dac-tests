using DacInterop;
using Xunit;
using Xunit.Abstractions;

namespace DacTests;

/// <summary>
/// Systematic tests for ISOSDacInterface5:
///   GetTieredVersions(methodDesc, rejitId, nativeCodeAddrs[], count, *needed)
///
/// Each method is tested with:
///   1. Valid MethodDesc + reasonable buffer
///   2. Valid MethodDesc + empty buffer (query needed count)
///   3. Zero MethodDesc (should return error, not crash)
///   4. Garbage MethodDesc (should return error, not crash)
///   5. Valid MethodDesc + negative rejitId
///   6. Valid MethodDesc + large rejitId
///   7. Large buffer (should not overflow)
/// </summary>
public class ISOSDacInterface5Tests : DacTestBase
{
    private const ulong GarbageAddr = 0xDEAD_BEEF_CAFE_BABEul;

    public ISOSDacInterface5Tests(DacTestFixture fixture, ITestOutputHelper output)
        : base(fixture, output) { }

    // ====================================================================
    // Helpers
    // ====================================================================

    private SosDac5? GetSosDac5()
    {
        IntPtr ptr = Fixture.Dac.QueryInterface(SosDac5.IID);
        return ptr != IntPtr.Zero ? new SosDac5(ptr) : null;
    }

    /// <summary>
    /// Finds a valid MethodDesc with native code by walking modules/tokens.
    /// </summary>
    private ulong GetFirstMethodDesc()
    {
        ulong module = GetFirstModule();
        if (module == 0) return 0;

        for (uint i = 1; i <= 10; i++)
        {
            uint token = 0x06000000 | i;
            HResult hr = Fixture.SosDac.GetMethodDescFromToken(module, token, out ulong md);
            if (hr.Succeeded && md != 0)
                return md;
        }
        return 0;
    }

    /// <summary>
    /// Finds a valid MethodDesc that has been jitted (HasNativeCode != 0).
    /// </summary>
    private ulong GetJittedMethodDesc()
    {
        ulong module = GetFirstModule();
        if (module == 0) return 0;

        for (uint i = 1; i <= 50; i++)
        {
            uint token = 0x06000000 | i;
            HResult hr = Fixture.SosDac.GetMethodDescFromToken(module, token, out ulong md);
            if (!hr.Succeeded || md == 0) continue;

            hr = Fixture.SosDac.GetMethodDescData(md, 0, out var data);
            if (hr.Succeeded && data.HasNativeCode != 0 && data.NativeCodeAddr != 0)
                return md;
        }
        return 0;
    }

    private ulong GetFirstModule()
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
        if (!hr.Succeeded) return 0;
        return modCount > 0 ? modules[0] : 0;
    }

    // ====================================================================
    // GetTieredVersions — valid MethodDesc
    // ====================================================================

    [Fact]
    public void GetTieredVersions_ValidMethodDesc()
    {
        if (SkipIfUnavailable()) return;
        using var dac5 = GetSosDac5();
        if (dac5 is null) { Output?.WriteLine("ISOSDacInterface5 not supported — skipping"); return; }

        ulong md = GetJittedMethodDesc();
        if (md == 0) { Output?.WriteLine("No jitted MethodDesc found — skipping"); return; }

        Span<DacpTieredVersionData> versions = stackalloc DacpTieredVersionData[16];
        HResult hr = dac5.GetTieredVersions(md, 0, versions, out int needed);
        Output?.WriteLine($"GetTieredVersions(0x{md:X}, rejitId=0, buf[16]): hr={hr}, needed={needed}");

        if (hr.Succeeded && needed > 0)
        {
            for (int i = 0; i < Math.Min(needed, 16); i++)
            {
                Output?.WriteLine($"  [{i}] NativeCodeAddr=0x{versions[i].NativeCodeAddr:X}, Tier={versions[i].Tier}, VersionNode=0x{versions[i].NativeCodeVersionNodePtr:X}");
            }
            // At least one version should have a non-zero code address for a jitted method
            Assert.True(versions[0].NativeCodeAddr != 0, "First tiered version should have non-zero NativeCodeAddr for a jitted method");
        }
    }

    [Fact]
    public void GetTieredVersions_ValidMethodDesc_EmptyBuffer_QueryNeeded()
    {
        if (SkipIfUnavailable()) return;
        using var dac5 = GetSosDac5();
        if (dac5 is null) { Output?.WriteLine("ISOSDacInterface5 not supported — skipping"); return; }

        ulong md = GetJittedMethodDesc();
        if (md == 0) { Output?.WriteLine("No jitted MethodDesc found — skipping"); return; }

        // Pass empty span — should return needed count without crashing
        HResult hr = dac5.GetTieredVersions(md, 0, Span<DacpTieredVersionData>.Empty, out int needed);
        Output?.WriteLine($"GetTieredVersions(0x{md:X}, rejitId=0, empty): hr={hr}, needed={needed}");
        // Must not crash — any HRESULT is acceptable
    }

    [Fact]
    public void GetTieredVersions_ValidMethodDesc_SingleSlot()
    {
        if (SkipIfUnavailable()) return;
        using var dac5 = GetSosDac5();
        if (dac5 is null) { Output?.WriteLine("ISOSDacInterface5 not supported — skipping"); return; }

        ulong md = GetJittedMethodDesc();
        if (md == 0) { Output?.WriteLine("No jitted MethodDesc found — skipping"); return; }

        // Pass buffer of size 1 — should fill with at least first version
        Span<DacpTieredVersionData> versions = stackalloc DacpTieredVersionData[1];
        HResult hr = dac5.GetTieredVersions(md, 0, versions, out int needed);
        Output?.WriteLine($"GetTieredVersions(0x{md:X}, rejitId=0, buf[1]): hr={hr}, needed={needed}");

        if (hr.Succeeded && needed > 0)
        {
            Output?.WriteLine($"  [0] NativeCodeAddr=0x{versions[0].NativeCodeAddr:X}, Tier={versions[0].Tier}");
        }
    }

    // ====================================================================
    // GetTieredVersions — zero/null address
    // ====================================================================

    [Fact]
    public void GetTieredVersions_ZeroMethodDesc()
    {
        if (SkipIfUnavailable()) return;
        using var dac5 = GetSosDac5();
        if (dac5 is null) { Output?.WriteLine("ISOSDacInterface5 not supported — skipping"); return; }

        Span<DacpTieredVersionData> versions = stackalloc DacpTieredVersionData[16];
        HResult hr = dac5.GetTieredVersions(0, 0, versions, out int needed);
        Assert.False(hr.Succeeded, "GetTieredVersions(0) should fail");
        Output?.WriteLine($"GetTieredVersions(0, rejitId=0): hr={hr}, needed={needed}");
    }

    [Fact]
    public void GetTieredVersions_ZeroMethodDesc_EmptyBuffer()
    {
        if (SkipIfUnavailable()) return;
        using var dac5 = GetSosDac5();
        if (dac5 is null) { Output?.WriteLine("ISOSDacInterface5 not supported — skipping"); return; }

        // Zero MD + empty buffer — double zero
        HResult hr = dac5.GetTieredVersions(0, 0, Span<DacpTieredVersionData>.Empty, out int needed);
        Assert.False(hr.Succeeded, "GetTieredVersions(0, empty) should fail");
        Output?.WriteLine($"GetTieredVersions(0, rejitId=0, empty): hr={hr}, needed={needed}");
    }

    // ====================================================================
    // GetTieredVersions — garbage address
    // ====================================================================

    [Fact]
    public void GetTieredVersions_GarbageMethodDesc()
    {
        if (SkipIfUnavailable()) return;
        using var dac5 = GetSosDac5();
        if (dac5 is null) { Output?.WriteLine("ISOSDacInterface5 not supported — skipping"); return; }

        Span<DacpTieredVersionData> versions = stackalloc DacpTieredVersionData[16];
        HResult hr = dac5.GetTieredVersions(GarbageAddr, 0, versions, out int needed);
        Assert.False(hr.Succeeded, "GetTieredVersions(garbage) should fail");
        Output?.WriteLine($"GetTieredVersions(garbage, rejitId=0): hr={hr}, needed={needed}");
    }

    [Fact]
    public void GetTieredVersions_GarbageMethodDesc_EmptyBuffer()
    {
        if (SkipIfUnavailable()) return;
        using var dac5 = GetSosDac5();
        if (dac5 is null) { Output?.WriteLine("ISOSDacInterface5 not supported — skipping"); return; }

        HResult hr = dac5.GetTieredVersions(GarbageAddr, 0, Span<DacpTieredVersionData>.Empty, out int needed);
        Assert.False(hr.Succeeded, "GetTieredVersions(garbage, empty) should fail");
        Output?.WriteLine($"GetTieredVersions(garbage, rejitId=0, empty): hr={hr}, needed={needed}");
    }

    // ====================================================================
    // GetTieredVersions — invalid rejitId
    // ====================================================================

    [Fact]
    public void GetTieredVersions_ValidMethodDesc_NegativeRejitId()
    {
        if (SkipIfUnavailable()) return;
        using var dac5 = GetSosDac5();
        if (dac5 is null) { Output?.WriteLine("ISOSDacInterface5 not supported — skipping"); return; }

        ulong md = GetJittedMethodDesc();
        if (md == 0) { Output?.WriteLine("No jitted MethodDesc found — skipping"); return; }

        // Negative rejitId — should return error or empty, not crash
        Span<DacpTieredVersionData> versions = stackalloc DacpTieredVersionData[16];
        HResult hr = dac5.GetTieredVersions(md, -1, versions, out int needed);
        Output?.WriteLine($"GetTieredVersions(0x{md:X}, rejitId=-1): hr={hr}, needed={needed}");
        // Must not crash — any HRESULT is acceptable
    }

    [Fact]
    public void GetTieredVersions_ValidMethodDesc_LargeRejitId()
    {
        if (SkipIfUnavailable()) return;
        using var dac5 = GetSosDac5();
        if (dac5 is null) { Output?.WriteLine("ISOSDacInterface5 not supported — skipping"); return; }

        ulong md = GetJittedMethodDesc();
        if (md == 0) { Output?.WriteLine("No jitted MethodDesc found — skipping"); return; }

        // Very large rejitId — should return error or empty, not crash
        Span<DacpTieredVersionData> versions = stackalloc DacpTieredVersionData[16];
        HResult hr = dac5.GetTieredVersions(md, int.MaxValue, versions, out int needed);
        Output?.WriteLine($"GetTieredVersions(0x{md:X}, rejitId=MaxValue): hr={hr}, needed={needed}");
        // Must not crash — any HRESULT is acceptable
    }

    // ====================================================================
    // GetTieredVersions — large buffer
    // ====================================================================

    [Fact]
    public void GetTieredVersions_ValidMethodDesc_LargeBuffer()
    {
        if (SkipIfUnavailable()) return;
        using var dac5 = GetSosDac5();
        if (dac5 is null) { Output?.WriteLine("ISOSDacInterface5 not supported — skipping"); return; }

        ulong md = GetJittedMethodDesc();
        if (md == 0) { Output?.WriteLine("No jitted MethodDesc found — skipping"); return; }

        // Large buffer — should not overflow or crash
        DacpTieredVersionData[] versions = new DacpTieredVersionData[1024];
        HResult hr = dac5.GetTieredVersions(md, 0, versions, out int needed);
        Output?.WriteLine($"GetTieredVersions(0x{md:X}, rejitId=0, buf[1024]): hr={hr}, needed={needed}");

        if (hr.Succeeded && needed > 0)
        {
            Output?.WriteLine($"  Found {needed} tiered version(s)");
            for (int i = 0; i < Math.Min(needed, 1024); i++)
            {
                Output?.WriteLine($"  [{i}] NativeCodeAddr=0x{versions[i].NativeCodeAddr:X}, Tier={versions[i].Tier}");
            }
        }
    }

    // ====================================================================
    // GetTieredVersions — non-jitted MethodDesc
    // ====================================================================

    [Fact]
    public void GetTieredVersions_NonJittedMethodDesc()
    {
        if (SkipIfUnavailable()) return;
        using var dac5 = GetSosDac5();
        if (dac5 is null) { Output?.WriteLine("ISOSDacInterface5 not supported — skipping"); return; }

        ulong md = GetFirstMethodDesc();
        if (md == 0) { Output?.WriteLine("No MethodDesc found — skipping"); return; }

        // The first MD found may or may not be jitted — exercise it regardless
        Span<DacpTieredVersionData> versions = stackalloc DacpTieredVersionData[16];
        HResult hr = dac5.GetTieredVersions(md, 0, versions, out int needed);
        Output?.WriteLine($"GetTieredVersions(0x{md:X} [first MD], rejitId=0): hr={hr}, needed={needed}");

        if (hr.Succeeded && needed > 0)
        {
            for (int i = 0; i < Math.Min(needed, 16); i++)
            {
                Output?.WriteLine($"  [{i}] NativeCodeAddr=0x{versions[i].NativeCodeAddr:X}, Tier={versions[i].Tier}");
            }
        }
    }

    // ====================================================================
    // Interface availability
    // ====================================================================

    [Fact]
    public void ISOSDacInterface5_CanBeQueried()
    {
        if (SkipIfUnavailable()) return;
        using var dac5 = GetSosDac5();
        Output?.WriteLine(dac5 is not null
            ? "ISOSDacInterface5 is available"
            : "ISOSDacInterface5 is NOT available (QI returned E_NOINTERFACE)");
    }
}
