using DacInterop;
using Xunit;
using Xunit.Abstractions;

namespace DacTests;

/// <summary>
/// Systematic tests for ISOSDacInterface7:
///   GetPendingReJITID(CLRDATA_ADDRESS methodDesc, int *pRejitId)
///   GetReJITInformation(CLRDATA_ADDRESS methodDesc, int rejitId, DacpReJitData2 *pRejitData)
///   GetProfilerModifiedILInformation(CLRDATA_ADDRESS methodDesc, DacpProfilerILData *pILData)
///   GetMethodsWithProfilerModifiedIL(CLRDATA_ADDRESS mod, CLRDATA_ADDRESS *methodDescs, int cMethodDescs, int *pcMethodDescs)
///
/// Each method is tested with valid, zero, garbage, and boundary inputs.
/// ReJIT and profiler-modified IL features are typically inactive in a normal dump,
/// so most "valid" calls are expected to return S_FALSE or E_FAIL — the key assertion
/// is that they don't crash.
/// </summary>
public class ISOSDacInterface7Tests : DacTestBase
{
    private const ulong GarbageAddr = 0xDEAD_BEEF_CAFE_BABEul;

    public ISOSDacInterface7Tests(DacTestFixture fixture, ITestOutputHelper output)
        : base(fixture, output) { }

    // ====================================================================
    // Helpers
    // ====================================================================

    private SosDac7? GetSosDac7()
    {
        IntPtr ptr = Fixture.Dac.QueryInterface(SosDac7.IID);
        return ptr != IntPtr.Zero ? new SosDac7(ptr) : null;
    }

    private ulong GetFirstMethodDesc()
    {
        ulong module = GetFirstModule();
        if (module == 0) return 0;

        for (uint i = 1; i <= 20; i++)
        {
            uint token = 0x06000000 | i;
            HResult hr = Fixture.SosDac.GetMethodDescFromToken(module, token, out ulong md);
            if (hr.Succeeded && md != 0)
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
    // Interface availability
    // ====================================================================

    [Fact]
    public void ISOSDacInterface7_CanBeQueried()
    {
        if (SkipIfUnavailable()) return;
        using var dac7 = GetSosDac7();
        Output?.WriteLine(dac7 is not null
            ? "ISOSDacInterface7 is available"
            : "ISOSDacInterface7 is NOT available (QI returned E_NOINTERFACE)");
    }

    // ====================================================================
    // GetPendingReJITID — valid MethodDesc
    // ====================================================================

    [Fact]
    public void GetPendingReJITID_ValidMethodDesc()
    {
        if (SkipIfUnavailable()) return;
        using var dac7 = GetSosDac7();
        if (dac7 is null) { Output?.WriteLine("ISOSDacInterface7 not supported — skipping"); return; }

        ulong md = GetFirstMethodDesc();
        if (md == 0) { Output?.WriteLine("No MethodDesc found — skipping"); return; }

        HResult hr = dac7.GetPendingReJITID(md, out int rejitId);
        Output?.WriteLine($"GetPendingReJITID(md=0x{md:X}): hr={hr}, rejitId={rejitId}");
        // No pending rejit expected in a normal dump — any HRESULT is fine, just no crash
    }

    [Fact]
    public void GetPendingReJITID_ZeroMethodDesc()
    {
        if (SkipIfUnavailable()) return;
        using var dac7 = GetSosDac7();
        if (dac7 is null) { Output?.WriteLine("ISOSDacInterface7 not supported — skipping"); return; }

        HResult hr = dac7.GetPendingReJITID(0, out int rejitId);
        Output?.WriteLine($"GetPendingReJITID(0): hr={hr}, rejitId={rejitId}");
        Assert.False(hr.Succeeded, "GetPendingReJITID(0) should fail");
    }

    [Fact]
    public void GetPendingReJITID_GarbageMethodDesc()
    {
        if (SkipIfUnavailable()) return;
        using var dac7 = GetSosDac7();
        if (dac7 is null) { Output?.WriteLine("ISOSDacInterface7 not supported — skipping"); return; }

        HResult hr = dac7.GetPendingReJITID(GarbageAddr, out int rejitId);
        Output?.WriteLine($"GetPendingReJITID(garbage=0x{GarbageAddr:X}): hr={hr}, rejitId={rejitId}");
        Assert.False(hr.Succeeded, "GetPendingReJITID(garbage) should fail");
    }

    [Fact]
    public void GetPendingReJITID_MultipleMethodDescs()
    {
        if (SkipIfUnavailable()) return;
        using var dac7 = GetSosDac7();
        if (dac7 is null) { Output?.WriteLine("ISOSDacInterface7 not supported — skipping"); return; }

        ulong module = GetFirstModule();
        if (module == 0) { Output?.WriteLine("No module found — skipping"); return; }

        int tested = 0;
        for (uint i = 1; i <= 30; i++)
        {
            uint token = 0x06000000 | i;
            HResult hr = Fixture.SosDac.GetMethodDescFromToken(module, token, out ulong md);
            if (!hr.Succeeded || md == 0) continue;

            hr = dac7.GetPendingReJITID(md, out int rejitId);
            Output?.WriteLine($"  MD=0x{md:X}: hr={hr}, rejitId={rejitId}");
            tested++;
        }
        Output?.WriteLine($"Tested {tested} MethodDescs without crash");
        Assert.True(tested > 0, "Should have found at least one MethodDesc to test");
    }

    // ====================================================================
    // GetReJITInformation — valid MethodDesc
    // ====================================================================

    [Fact]
    public void GetReJITInformation_ValidMethodDesc_RejitId0()
    {
        if (SkipIfUnavailable()) return;
        using var dac7 = GetSosDac7();
        if (dac7 is null) { Output?.WriteLine("ISOSDacInterface7 not supported — skipping"); return; }

        ulong md = GetFirstMethodDesc();
        if (md == 0) { Output?.WriteLine("No MethodDesc found — skipping"); return; }

        HResult hr = dac7.GetReJITInformation(md, 0, out var data);
        Output?.WriteLine($"GetReJITInformation(md=0x{md:X}, rejitId=0): hr={hr}");
        Output?.WriteLine($"  RejitID={data.RejitID}, Flags={data.Flags}, IL=0x{data.IL:X}, ILCodeVersionNodePtr=0x{data.ILCodeVersionNodePtr:X}");
        // rejitId=0 is the original version — may succeed or fail depending on DAC version
    }

    [Fact]
    public void GetReJITInformation_ZeroMethodDesc()
    {
        if (SkipIfUnavailable()) return;
        using var dac7 = GetSosDac7();
        if (dac7 is null) { Output?.WriteLine("ISOSDacInterface7 not supported — skipping"); return; }

        HResult hr = dac7.GetReJITInformation(0, 0, out var data);
        Output?.WriteLine($"GetReJITInformation(0, 0): hr={hr}");
        Assert.False(hr.Succeeded, "GetReJITInformation(0) should fail");
    }

    [Fact]
    public void GetReJITInformation_GarbageMethodDesc()
    {
        if (SkipIfUnavailable()) return;
        using var dac7 = GetSosDac7();
        if (dac7 is null) { Output?.WriteLine("ISOSDacInterface7 not supported — skipping"); return; }

        HResult hr = dac7.GetReJITInformation(GarbageAddr, 0, out var data);
        Output?.WriteLine($"GetReJITInformation(garbage=0x{GarbageAddr:X}, 0): hr={hr}");
        Assert.False(hr.Succeeded, "GetReJITInformation(garbage) should fail");
    }

    [Fact]
    public void GetReJITInformation_ValidMethodDesc_LargeRejitId()
    {
        if (SkipIfUnavailable()) return;
        using var dac7 = GetSosDac7();
        if (dac7 is null) { Output?.WriteLine("ISOSDacInterface7 not supported — skipping"); return; }

        ulong md = GetFirstMethodDesc();
        if (md == 0) { Output?.WriteLine("No MethodDesc found — skipping"); return; }

        HResult hr = dac7.GetReJITInformation(md, int.MaxValue, out var data);
        Output?.WriteLine($"GetReJITInformation(md=0x{md:X}, rejitId=MaxValue): hr={hr}");
        // Large rejitId should fail gracefully, not crash
    }

    [Fact]
    public void GetReJITInformation_ValidMethodDesc_NegativeRejitId()
    {
        if (SkipIfUnavailable()) return;
        using var dac7 = GetSosDac7();
        if (dac7 is null) { Output?.WriteLine("ISOSDacInterface7 not supported — skipping"); return; }

        ulong md = GetFirstMethodDesc();
        if (md == 0) { Output?.WriteLine("No MethodDesc found — skipping"); return; }

        HResult hr = dac7.GetReJITInformation(md, -1, out var data);
        Output?.WriteLine($"GetReJITInformation(md=0x{md:X}, rejitId=-1): hr={hr}");
        // Negative rejitId should fail gracefully, not crash
    }

    // ====================================================================
    // GetProfilerModifiedILInformation — valid MethodDesc
    // ====================================================================

    [Fact]
    public void GetProfilerModifiedILInformation_ValidMethodDesc()
    {
        if (SkipIfUnavailable()) return;
        using var dac7 = GetSosDac7();
        if (dac7 is null) { Output?.WriteLine("ISOSDacInterface7 not supported — skipping"); return; }

        ulong md = GetFirstMethodDesc();
        if (md == 0) { Output?.WriteLine("No MethodDesc found — skipping"); return; }

        HResult hr = dac7.GetProfilerModifiedILInformation(md, out var data);
        Output?.WriteLine($"GetProfilerModifiedILInformation(md=0x{md:X}): hr={hr}");
        Output?.WriteLine($"  Type={data.Type}, IL=0x{data.IL:X}, RejitID={data.RejitID}");
        // No profiler attached in our dump — result may vary but should not crash
    }

    [Fact]
    public void GetProfilerModifiedILInformation_ZeroMethodDesc()
    {
        if (SkipIfUnavailable()) return;
        using var dac7 = GetSosDac7();
        if (dac7 is null) { Output?.WriteLine("ISOSDacInterface7 not supported — skipping"); return; }

        HResult hr = dac7.GetProfilerModifiedILInformation(0, out var data);
        Output?.WriteLine($"GetProfilerModifiedILInformation(0): hr={hr}");
        Assert.False(hr.Succeeded, "GetProfilerModifiedILInformation(0) should fail");
    }

    [Fact]
    public void GetProfilerModifiedILInformation_GarbageMethodDesc()
    {
        if (SkipIfUnavailable()) return;
        using var dac7 = GetSosDac7();
        if (dac7 is null) { Output?.WriteLine("ISOSDacInterface7 not supported — skipping"); return; }

        HResult hr = dac7.GetProfilerModifiedILInformation(GarbageAddr, out var data);
        Output?.WriteLine($"GetProfilerModifiedILInformation(garbage=0x{GarbageAddr:X}): hr={hr}");
        Assert.False(hr.Succeeded, "GetProfilerModifiedILInformation(garbage) should fail");
    }

    [Fact]
    public void GetProfilerModifiedILInformation_MultipleMethodDescs()
    {
        if (SkipIfUnavailable()) return;
        using var dac7 = GetSosDac7();
        if (dac7 is null) { Output?.WriteLine("ISOSDacInterface7 not supported — skipping"); return; }

        ulong module = GetFirstModule();
        if (module == 0) { Output?.WriteLine("No module found — skipping"); return; }

        int tested = 0;
        for (uint i = 1; i <= 30; i++)
        {
            uint token = 0x06000000 | i;
            HResult hr = Fixture.SosDac.GetMethodDescFromToken(module, token, out ulong md);
            if (!hr.Succeeded || md == 0) continue;

            hr = dac7.GetProfilerModifiedILInformation(md, out var data);
            Output?.WriteLine($"  MD=0x{md:X}: hr={hr}, Type={data.Type}, IL=0x{data.IL:X}");
            tested++;
        }
        Output?.WriteLine($"Tested {tested} MethodDescs without crash");
        Assert.True(tested > 0, "Should have found at least one MethodDesc to test");
    }

    // ====================================================================
    // GetMethodsWithProfilerModifiedIL — valid module
    // ====================================================================

    [Fact]
    public void GetMethodsWithProfilerModifiedIL_ValidModule()
    {
        if (SkipIfUnavailable()) return;
        using var dac7 = GetSosDac7();
        if (dac7 is null) { Output?.WriteLine("ISOSDacInterface7 not supported — skipping"); return; }

        ulong module = GetFirstModule();
        if (module == 0) { Output?.WriteLine("No module found — skipping"); return; }

        ulong[] buffer = new ulong[64];
        HResult hr = dac7.GetMethodsWithProfilerModifiedIL(module, buffer, out int needed);
        Output?.WriteLine($"GetMethodsWithProfilerModifiedIL(module=0x{module:X}, buf=64): hr={hr}, needed={needed}");
        // No profiler attached — likely returns S_OK with needed=0, or E_FAIL
    }

    [Fact]
    public void GetMethodsWithProfilerModifiedIL_ValidModule_EmptyBuffer()
    {
        if (SkipIfUnavailable()) return;
        using var dac7 = GetSosDac7();
        if (dac7 is null) { Output?.WriteLine("ISOSDacInterface7 not supported — skipping"); return; }

        ulong module = GetFirstModule();
        if (module == 0) { Output?.WriteLine("No module found — skipping"); return; }

        // Pass empty buffer to query needed count
        HResult hr = dac7.GetMethodsWithProfilerModifiedIL(module, Span<ulong>.Empty, out int needed);
        Output?.WriteLine($"GetMethodsWithProfilerModifiedIL(module=0x{module:X}, buf=0): hr={hr}, needed={needed}");
        // Should not crash even with zero-length buffer
    }

    [Fact]
    public void GetMethodsWithProfilerModifiedIL_ZeroModule()
    {
        if (SkipIfUnavailable()) return;
        using var dac7 = GetSosDac7();
        if (dac7 is null) { Output?.WriteLine("ISOSDacInterface7 not supported — skipping"); return; }

        ulong[] buffer = new ulong[16];
        HResult hr = dac7.GetMethodsWithProfilerModifiedIL(0, buffer, out int needed);
        Output?.WriteLine($"GetMethodsWithProfilerModifiedIL(0): hr={hr}, needed={needed}");
        Assert.False(hr.Succeeded, "GetMethodsWithProfilerModifiedIL(0) should fail");
    }

    [Fact]
    public void GetMethodsWithProfilerModifiedIL_GarbageModule()
    {
        if (SkipIfUnavailable()) return;
        using var dac7 = GetSosDac7();
        if (dac7 is null) { Output?.WriteLine("ISOSDacInterface7 not supported — skipping"); return; }

        ulong[] buffer = new ulong[16];
        HResult hr = dac7.GetMethodsWithProfilerModifiedIL(GarbageAddr, buffer, out int needed);
        Output?.WriteLine($"GetMethodsWithProfilerModifiedIL(garbage=0x{GarbageAddr:X}): hr={hr}, needed={needed}");
        Assert.False(hr.Succeeded, "GetMethodsWithProfilerModifiedIL(garbage) should fail");
    }

    [Fact]
    public void GetMethodsWithProfilerModifiedIL_MultipleModules()
    {
        if (SkipIfUnavailable()) return;
        using var dac7 = GetSosDac7();
        if (dac7 is null) { Output?.WriteLine("ISOSDacInterface7 not supported — skipping"); return; }

        HResult hr = Fixture.SosDac.GetAppDomainStoreData(out var store);
        if (!hr.Succeeded || store.DomainCount == 0) { Output?.WriteLine("No domains — skipping"); return; }

        ulong[] domains = new ulong[store.DomainCount];
        hr = Fixture.SosDac.GetAppDomainList(domains, out uint domainCount);
        if (!hr.Succeeded || domainCount == 0) { Output?.WriteLine("No domains — skipping"); return; }

        int tested = 0;
        foreach (ulong domain in domains[..(int)domainCount])
        {
            ulong[] assemblies = new ulong[128];
            hr = Fixture.SosDac.GetAssemblyList(domain, assemblies, out int asmCount);
            if (!hr.Succeeded) continue;

            foreach (ulong asm in assemblies[..asmCount])
            {
                ulong[] modules = new ulong[16];
                hr = Fixture.SosDac.GetAssemblyModuleList(asm, modules, out uint modCount);
                if (!hr.Succeeded) continue;

                foreach (ulong mod in modules[..(int)modCount])
                {
                    ulong[] buffer = new ulong[64];
                    hr = dac7.GetMethodsWithProfilerModifiedIL(mod, buffer, out int needed);
                    Output?.WriteLine($"  Module=0x{mod:X}: hr={hr}, needed={needed}");
                    tested++;
                }
            }
        }
        Output?.WriteLine($"Tested {tested} modules without crash");
        Assert.True(tested > 0, "Should have found at least one module to test");
    }

    // ====================================================================
    // Boundary: small/misaligned/max addresses
    // ====================================================================

    [Fact]
    public void GetPendingReJITID_SmallAddress()
    {
        if (SkipIfUnavailable()) return;
        using var dac7 = GetSosDac7();
        if (dac7 is null) { Output?.WriteLine("ISOSDacInterface7 not supported — skipping"); return; }

        HResult hr = dac7.GetPendingReJITID(0x1000, out int rejitId);
        Output?.WriteLine($"GetPendingReJITID(0x1000): hr={hr}");
        Assert.False(hr.Succeeded, "GetPendingReJITID(0x1000) should fail");
    }

    /// <summary>
    /// DAC CRASH: GetPendingReJITID(0xFFFFFFFFFFFFFFFF) crashes the process.
    /// Input: methodDesc = ulong.MaxValue
    /// The DAC attempts to read memory at the max address, causing a SIGSEGV.
    /// All ISOSDacInterface7 methods that accept CLRDATA_ADDRESS crash with MaxValue.
    /// </summary>
    [Fact]
    public void GetPendingReJITID_MaxAddress()
    {
        if (SkipIfUnavailable()) return;
        using var dac7 = GetSosDac7();
        if (dac7 is null) { Output?.WriteLine("ISOSDacInterface7 not supported — skipping"); return; }

        HResult hr = dac7.GetPendingReJITID(ulong.MaxValue, out int rejitId);
        Output?.WriteLine($"GetPendingReJITID(MaxValue): hr={hr}");
        Assert.False(hr.Succeeded, "GetPendingReJITID(MaxValue) should fail");
    }

    [Fact]
    public void GetPendingReJITID_MisalignedAddress()
    {
        if (SkipIfUnavailable()) return;
        using var dac7 = GetSosDac7();
        if (dac7 is null) { Output?.WriteLine("ISOSDacInterface7 not supported — skipping"); return; }

        ulong md = GetFirstMethodDesc();
        if (md == 0) { Output?.WriteLine("No MethodDesc found — skipping"); return; }

        HResult hr = dac7.GetPendingReJITID(md + 1, out int rejitId);
        Output?.WriteLine($"GetPendingReJITID(misaligned=0x{md + 1:X}): hr={hr}");
        // Must not crash
    }

    [Fact]
    public void GetReJITInformation_SmallAddress()
    {
        if (SkipIfUnavailable()) return;
        using var dac7 = GetSosDac7();
        if (dac7 is null) { Output?.WriteLine("ISOSDacInterface7 not supported — skipping"); return; }

        HResult hr = dac7.GetReJITInformation(0x1000, 0, out var data);
        Output?.WriteLine($"GetReJITInformation(0x1000, 0): hr={hr}");
        Assert.False(hr.Succeeded, "GetReJITInformation(0x1000) should fail");
    }

    /// <summary>
    /// DAC CRASH: GetReJITInformation(0xFFFFFFFFFFFFFFFF, 0) crashes the process.
    /// Input: methodDesc = ulong.MaxValue, rejitId = 0
    /// The DAC attempts to read memory at the max address, causing a SIGSEGV.
    /// </summary>
    [Fact]
    public void GetReJITInformation_MaxAddress()
    {
        if (SkipIfUnavailable()) return;
        using var dac7 = GetSosDac7();
        if (dac7 is null) { Output?.WriteLine("ISOSDacInterface7 not supported — skipping"); return; }

        HResult hr = dac7.GetReJITInformation(ulong.MaxValue, 0, out var data);
        Output?.WriteLine($"GetReJITInformation(MaxValue, 0): hr={hr}");
        Assert.False(hr.Succeeded, "GetReJITInformation(MaxValue) should fail");
    }

    [Fact]
    public void GetProfilerModifiedILInformation_SmallAddress()
    {
        if (SkipIfUnavailable()) return;
        using var dac7 = GetSosDac7();
        if (dac7 is null) { Output?.WriteLine("ISOSDacInterface7 not supported — skipping"); return; }

        HResult hr = dac7.GetProfilerModifiedILInformation(0x1000, out var data);
        Output?.WriteLine($"GetProfilerModifiedILInformation(0x1000): hr={hr}");
        Assert.False(hr.Succeeded, "GetProfilerModifiedILInformation(0x1000) should fail");
    }

    /// <summary>
    /// DAC CRASH: GetProfilerModifiedILInformation(0xFFFFFFFFFFFFFFFF) crashes the process.
    /// Input: methodDesc = ulong.MaxValue
    /// The DAC attempts to read memory at the max address, causing a SIGSEGV.
    /// </summary>
    [Fact]
    public void GetProfilerModifiedILInformation_MaxAddress()
    {
        if (SkipIfUnavailable()) return;
        using var dac7 = GetSosDac7();
        if (dac7 is null) { Output?.WriteLine("ISOSDacInterface7 not supported — skipping"); return; }

        HResult hr = dac7.GetProfilerModifiedILInformation(ulong.MaxValue, out var data);
        Output?.WriteLine($"GetProfilerModifiedILInformation(MaxValue): hr={hr}");
        Assert.False(hr.Succeeded, "GetProfilerModifiedILInformation(MaxValue) should fail");
    }

    [Fact]
    public void GetMethodsWithProfilerModifiedIL_SmallAddress()
    {
        if (SkipIfUnavailable()) return;
        using var dac7 = GetSosDac7();
        if (dac7 is null) { Output?.WriteLine("ISOSDacInterface7 not supported — skipping"); return; }

        ulong[] buffer = new ulong[16];
        HResult hr = dac7.GetMethodsWithProfilerModifiedIL(0x1000, buffer, out int needed);
        Output?.WriteLine($"GetMethodsWithProfilerModifiedIL(0x1000): hr={hr}, needed={needed}");
        Assert.False(hr.Succeeded, "GetMethodsWithProfilerModifiedIL(0x1000) should fail");
    }

    /// <summary>
    /// DAC CRASH: GetMethodsWithProfilerModifiedIL(0xFFFFFFFFFFFFFFFF) crashes the process.
    /// Input: module = ulong.MaxValue
    /// The DAC attempts to read memory at the max address, causing a SIGSEGV.
    /// </summary>
    [Fact]
    public void GetMethodsWithProfilerModifiedIL_MaxAddress()
    {
        if (SkipIfUnavailable()) return;
        using var dac7 = GetSosDac7();
        if (dac7 is null) { Output?.WriteLine("ISOSDacInterface7 not supported — skipping"); return; }

        ulong[] buffer = new ulong[16];
        HResult hr = dac7.GetMethodsWithProfilerModifiedIL(ulong.MaxValue, buffer, out int needed);
        Output?.WriteLine($"GetMethodsWithProfilerModifiedIL(MaxValue): hr={hr}, needed={needed}");
        Assert.False(hr.Succeeded, "GetMethodsWithProfilerModifiedIL(MaxValue) should fail");
    }
}
