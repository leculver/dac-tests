using DacInterop;
using Xunit;
using Xunit.Abstractions;

namespace DacTests;

/// <summary>
/// Systematic tests for ISOSDacInterface6:
///   GetMethodTableCollectibleData(CLRDATA_ADDRESS mt, DacpMethodTableCollectibleData *data)
///
/// Each method is tested with:
///   1. Valid MethodTable (System.Object MT from globals)
///   2. Valid MethodTable obtained by walking modules
///   3. Zero MethodTable (should return error, not crash)
///   4. Garbage MethodTable (should return error, not crash)
///   5. Multiple valid MethodTables from different assemblies
///   6. String MethodTable
/// </summary>
public class ISOSDacInterface6Tests : DacTestBase
{
    private const ulong GarbageAddr = 0xDEAD_BEEF_CAFE_BABEul;

    public ISOSDacInterface6Tests(DacTestFixture fixture, ITestOutputHelper output)
        : base(fixture, output) { }

    // ====================================================================
    // Helpers
    // ====================================================================

    private SosDac6? GetSosDac6()
    {
        IntPtr ptr = Fixture.Dac.QueryInterface(SosDac6.IID);
        return ptr != IntPtr.Zero ? new SosDac6(ptr) : null;
    }

    private ulong GetObjectMethodTable()
    {
        HResult hr = Fixture.SosDac.GetUsefulGlobals(out var globals);
        if (hr.Succeeded && globals.ObjectMethodTable != 0)
            return globals.ObjectMethodTable;
        return GetFirstMethodTable();
    }

    private ulong GetStringMethodTable()
    {
        HResult hr = Fixture.SosDac.GetUsefulGlobals(out var globals);
        return hr.Succeeded ? globals.StringMethodTable : 0;
    }

    private ulong GetFirstMethodTable()
    {
        ulong module = GetFirstModule();
        if (module == 0) return 0;

        for (uint i = 1; i <= 20; i++)
        {
            uint token = 0x06000000 | i;
            HResult hr = Fixture.SosDac.GetMethodDescFromToken(module, token, out ulong md);
            if (!hr.Succeeded || md == 0) continue;

            hr = Fixture.SosDac.GetMethodDescData(md, 0, out var data);
            if (hr.Succeeded && data.MethodTablePtr != 0)
                return data.MethodTablePtr;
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
    public void ISOSDacInterface6_CanBeQueried()
    {
        if (SkipIfUnavailable()) return;
        using var dac6 = GetSosDac6();
        Output?.WriteLine(dac6 is not null
            ? "ISOSDacInterface6 is available"
            : "ISOSDacInterface6 is NOT available (QI returned E_NOINTERFACE)");
    }

    // ====================================================================
    // GetMethodTableCollectibleData — valid MethodTable (System.Object)
    // ====================================================================

    [Fact]
    public void GetMethodTableCollectibleData_ObjectMethodTable()
    {
        if (SkipIfUnavailable()) return;
        using var dac6 = GetSosDac6();
        if (dac6 is null) { Output?.WriteLine("ISOSDacInterface6 not supported — skipping"); return; }

        ulong mt = GetObjectMethodTable();
        if (mt == 0) { Output?.WriteLine("No Object MethodTable found — skipping"); return; }

        HResult hr = dac6.GetMethodTableCollectibleData(mt, out var data);
        Output?.WriteLine($"GetMethodTableCollectibleData(System.Object MT=0x{mt:X}): hr={hr}");
        Output?.WriteLine($"  Collectible={data.Collectible}, LoaderAllocatorObjectHandle=0x{data.LoaderAllocatorObjectHandle:X}");

        Assert.True(hr.Succeeded, $"GetMethodTableCollectibleData(System.Object) should succeed, got hr={hr}");
        // System.Object is NOT collectible
        Assert.Equal(0, data.Collectible);
    }

    // ====================================================================
    // GetMethodTableCollectibleData — valid MethodTable (String)
    // ====================================================================

    [Fact]
    public void GetMethodTableCollectibleData_StringMethodTable()
    {
        if (SkipIfUnavailable()) return;
        using var dac6 = GetSosDac6();
        if (dac6 is null) { Output?.WriteLine("ISOSDacInterface6 not supported — skipping"); return; }

        ulong mt = GetStringMethodTable();
        if (mt == 0) { Output?.WriteLine("No String MethodTable found — skipping"); return; }

        HResult hr = dac6.GetMethodTableCollectibleData(mt, out var data);
        Output?.WriteLine($"GetMethodTableCollectibleData(System.String MT=0x{mt:X}): hr={hr}");
        Output?.WriteLine($"  Collectible={data.Collectible}, LoaderAllocatorObjectHandle=0x{data.LoaderAllocatorObjectHandle:X}");

        Assert.True(hr.Succeeded, $"GetMethodTableCollectibleData(System.String) should succeed, got hr={hr}");
        // System.String is NOT collectible
        Assert.Equal(0, data.Collectible);
    }

    // ====================================================================
    // GetMethodTableCollectibleData — valid MethodTable from module walk
    // ====================================================================

    [Fact]
    public void GetMethodTableCollectibleData_FirstMethodTable()
    {
        if (SkipIfUnavailable()) return;
        using var dac6 = GetSosDac6();
        if (dac6 is null) { Output?.WriteLine("ISOSDacInterface6 not supported — skipping"); return; }

        ulong mt = GetFirstMethodTable();
        if (mt == 0) { Output?.WriteLine("No MethodTable found via module walk — skipping"); return; }

        HResult hr = dac6.GetMethodTableCollectibleData(mt, out var data);
        Output?.WriteLine($"GetMethodTableCollectibleData(first MT=0x{mt:X}): hr={hr}");
        Output?.WriteLine($"  Collectible={data.Collectible}, LoaderAllocatorObjectHandle=0x{data.LoaderAllocatorObjectHandle:X}");

        Assert.True(hr.Succeeded, $"GetMethodTableCollectibleData(first MT) should succeed, got hr={hr}");
    }

    // ====================================================================
    // GetMethodTableCollectibleData — multiple MTs from different tokens
    // ====================================================================

    [Fact]
    public void GetMethodTableCollectibleData_MultipleMTs()
    {
        if (SkipIfUnavailable()) return;
        using var dac6 = GetSosDac6();
        if (dac6 is null) { Output?.WriteLine("ISOSDacInterface6 not supported — skipping"); return; }

        ulong module = GetFirstModule();
        if (module == 0) { Output?.WriteLine("No module found — skipping"); return; }

        int tested = 0;
        for (uint i = 1; i <= 50; i++)
        {
            uint token = 0x06000000 | i;
            HResult hr = Fixture.SosDac.GetMethodDescFromToken(module, token, out ulong md);
            if (!hr.Succeeded || md == 0) continue;

            hr = Fixture.SosDac.GetMethodDescData(md, 0, out var descData);
            if (!hr.Succeeded || descData.MethodTablePtr == 0) continue;

            ulong mt = descData.MethodTablePtr;
            hr = dac6.GetMethodTableCollectibleData(mt, out var data);
            Output?.WriteLine($"  MT=0x{mt:X}: hr={hr}, Collectible={data.Collectible}, LoaderAllocator=0x{data.LoaderAllocatorObjectHandle:X}");
            tested++;
        }
        Output?.WriteLine($"Tested {tested} MethodTables without crash");
        Assert.True(tested > 0, "Should have found at least one MethodTable to test");
    }

    // ====================================================================
    // GetMethodTableCollectibleData — zero MethodTable
    // ====================================================================

    [Fact]
    public void GetMethodTableCollectibleData_ZeroMethodTable()
    {
        if (SkipIfUnavailable()) return;
        using var dac6 = GetSosDac6();
        if (dac6 is null) { Output?.WriteLine("ISOSDacInterface6 not supported — skipping"); return; }

        HResult hr = dac6.GetMethodTableCollectibleData(0, out var data);
        Output?.WriteLine($"GetMethodTableCollectibleData(0): hr={hr}");
        Output?.WriteLine($"  Collectible={data.Collectible}, LoaderAllocatorObjectHandle=0x{data.LoaderAllocatorObjectHandle:X}");

        Assert.False(hr.Succeeded, "GetMethodTableCollectibleData(0) should fail");
    }

    // ====================================================================
    // GetMethodTableCollectibleData — garbage MethodTable
    // ====================================================================

    [Fact]
    public void GetMethodTableCollectibleData_GarbageMethodTable()
    {
        if (SkipIfUnavailable()) return;
        using var dac6 = GetSosDac6();
        if (dac6 is null) { Output?.WriteLine("ISOSDacInterface6 not supported — skipping"); return; }

        HResult hr = dac6.GetMethodTableCollectibleData(GarbageAddr, out var data);
        Output?.WriteLine($"GetMethodTableCollectibleData(garbage=0x{GarbageAddr:X}): hr={hr}");
        Output?.WriteLine($"  Collectible={data.Collectible}, LoaderAllocatorObjectHandle=0x{data.LoaderAllocatorObjectHandle:X}");

        Assert.False(hr.Succeeded, "GetMethodTableCollectibleData(garbage) should fail");
    }

    // ====================================================================
    // GetMethodTableCollectibleData — misaligned address
    // ====================================================================

    [Fact]
    public void GetMethodTableCollectibleData_MisalignedAddress()
    {
        if (SkipIfUnavailable()) return;
        using var dac6 = GetSosDac6();
        if (dac6 is null) { Output?.WriteLine("ISOSDacInterface6 not supported — skipping"); return; }

        // Take a valid MT and add 1 to misalign it
        ulong mt = GetObjectMethodTable();
        if (mt == 0) { Output?.WriteLine("No Object MethodTable found — skipping"); return; }

        ulong misaligned = mt + 1;
        HResult hr = dac6.GetMethodTableCollectibleData(misaligned, out var data);
        Output?.WriteLine($"GetMethodTableCollectibleData(misaligned=0x{misaligned:X}): hr={hr}");
        // Must not crash — any HRESULT is acceptable
    }

    // ====================================================================
    // GetMethodTableCollectibleData — address just past valid MT
    // ====================================================================

    [Fact]
    public void GetMethodTableCollectibleData_AdjacentToValidMT()
    {
        if (SkipIfUnavailable()) return;
        using var dac6 = GetSosDac6();
        if (dac6 is null) { Output?.WriteLine("ISOSDacInterface6 not supported — skipping"); return; }

        ulong mt = GetObjectMethodTable();
        if (mt == 0) { Output?.WriteLine("No Object MethodTable found — skipping"); return; }

        // Try address 8 bytes past valid MT — likely inside the MT struct but wrong start
        ulong adjacent = mt + 8;
        HResult hr = dac6.GetMethodTableCollectibleData(adjacent, out var data);
        Output?.WriteLine($"GetMethodTableCollectibleData(adjacent=0x{adjacent:X}): hr={hr}");
        // Must not crash — any HRESULT is acceptable
    }

    // ====================================================================
    // GetMethodTableCollectibleData — small address (low memory region)
    // ====================================================================

    [Fact]
    public void GetMethodTableCollectibleData_SmallAddress()
    {
        if (SkipIfUnavailable()) return;
        using var dac6 = GetSosDac6();
        if (dac6 is null) { Output?.WriteLine("ISOSDacInterface6 not supported — skipping"); return; }

        // Very low address — typically unmapped
        HResult hr = dac6.GetMethodTableCollectibleData(0x1000, out var data);
        Output?.WriteLine($"GetMethodTableCollectibleData(0x1000): hr={hr}");
        Assert.False(hr.Succeeded, "GetMethodTableCollectibleData(0x1000) should fail");
    }

    // ====================================================================
    // GetMethodTableCollectibleData — max address
    // ====================================================================

    [Fact]
    public void GetMethodTableCollectibleData_MaxAddress()
    {
        if (SkipIfUnavailable()) return;
        using var dac6 = GetSosDac6();
        if (dac6 is null) { Output?.WriteLine("ISOSDacInterface6 not supported — skipping"); return; }

        HResult hr = dac6.GetMethodTableCollectibleData(ulong.MaxValue, out var data);
        Output?.WriteLine($"GetMethodTableCollectibleData(0x{ulong.MaxValue:X}): hr={hr}");
        Assert.False(hr.Succeeded, "GetMethodTableCollectibleData(MaxValue) should fail");
    }
}
