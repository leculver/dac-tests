using DacInterop;
using Xunit;
using Xunit.Abstractions;

namespace DacTests;

/// <summary>
/// Systematic tests for ISOSDacInterface14:
///   GetStaticBaseAddress(CLRDATA_ADDRESS methodTable, CLRDATA_ADDRESS *nonGCStaticsAddress, CLRDATA_ADDRESS *GCStaticsAddress)
///   GetThreadStaticBaseAddress(CLRDATA_ADDRESS methodTable, CLRDATA_ADDRESS thread, CLRDATA_ADDRESS *nonGCStaticsAddress, CLRDATA_ADDRESS *GCStaticsAddress)
///   GetMethodTableInitializationFlags(CLRDATA_ADDRESS methodTable, MethodTableInitializationFlags *initializationStatus)
///
/// UUID: 9aa22aca-6dc6-4a0c-b4e0-70d2416b9837
/// Defined in: runtime/src/coreclr/inc/sospriv.idl
///
/// These methods deal with static field base addresses and initialization state of MethodTables.
/// GetStaticBaseAddress returns the GC and non-GC static base for a given MethodTable.
/// GetThreadStaticBaseAddress returns per-thread static bases.
/// GetMethodTableInitializationFlags returns whether the type has been initialized (.cctor run).
/// </summary>
public class ISOSDacInterface14Tests : DacTestBase
{
    private const ulong GarbageAddr = 0xDEAD_BEEF_CAFE_BABEul;
    private const ulong SmallAddr = 0x1000ul;
    private const ulong MisalignedAddr = 0x1001ul;

    public ISOSDacInterface14Tests(DacTestFixture fixture, ITestOutputHelper output)
        : base(fixture, output) { }

    // ====================================================================
    // Helpers
    // ====================================================================

    private SosDac14? GetSosDac14()
    {
        IntPtr ptr = Fixture.Dac.QueryInterface(SosDac14.IID);
        return ptr != IntPtr.Zero ? new SosDac14(ptr) : null;
    }

    private ulong GetFirstThread()
    {
        HResult hr = Fixture.SosDac.GetThreadStoreData(out var data);
        Assert.True(hr.Succeeded, $"GetThreadStoreData prerequisite failed: {hr}");
        return data.FirstThread;
    }

    private ulong GetFirstModule()
    {
        HResult hr = Fixture.SosDac.GetAppDomainStoreData(out var store);
        Assert.True(hr.Succeeded, $"GetAppDomainStoreData failed: {hr}");
        if (store.DomainCount == 0) return 0;

        ulong[] domains = new ulong[store.DomainCount];
        hr = Fixture.SosDac.GetAppDomainList(domains, out uint domainCount);
        Assert.True(hr.Succeeded, $"GetAppDomainList failed: {hr}");
        if (domainCount == 0) return 0;

        ulong[] assemblies = new ulong[128];
        hr = Fixture.SosDac.GetAssemblyList(domains[0], assemblies, out int asmCount);
        Assert.True(hr.Succeeded, $"GetAssemblyList failed: {hr}");
        if (asmCount == 0) return 0;

        ulong[] modules = new ulong[16];
        hr = Fixture.SosDac.GetAssemblyModuleList(assemblies[0], modules, out uint modCount);
        Assert.True(hr.Succeeded, $"GetAssemblyModuleList failed: {hr}");
        return modCount > 0 ? modules[0] : 0;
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

    /// <summary>Gets System.Object MethodTable from useful globals.</summary>
    private ulong GetObjectMethodTable()
    {
        HResult hr = Fixture.SosDac.GetUsefulGlobals(out var globals);
        if (hr.Succeeded && globals.ObjectMethodTable != 0)
            return globals.ObjectMethodTable;
        return GetFirstMethodTable();
    }

    /// <summary>Gets the String MethodTable from useful globals.</summary>
    private ulong GetStringMethodTable()
    {
        HResult hr = Fixture.SosDac.GetUsefulGlobals(out var globals);
        return hr.Succeeded ? globals.StringMethodTable : 0;
    }

    // ====================================================================
    // Interface availability
    // ====================================================================

    [Fact]
    public void ISOSDacInterface14_CanBeQueried()
    {
        if (SkipIfUnavailable()) return;
        using var dac14 = GetSosDac14();
        Output?.WriteLine(dac14 is not null
            ? "ISOSDacInterface14 is available"
            : "ISOSDacInterface14 is NOT available (QI returned E_NOINTERFACE)");
    }

    // ====================================================================
    // GetStaticBaseAddress
    // ====================================================================

    [Fact]
    public void GetStaticBaseAddress_Zero()
    {
        if (SkipIfUnavailable()) return;
        using var dac14 = GetSosDac14();
        if (dac14 is null) { Output?.WriteLine("ISOSDacInterface14 not supported — skipping"); return; }

        HResult hr = dac14.GetStaticBaseAddress(0, out ulong nonGC, out ulong gc);
        Output?.WriteLine($"GetStaticBaseAddress(0): hr={hr}, nonGC=0x{nonGC:X}, gc=0x{gc:X}");
    }

    [Fact]
    public void GetStaticBaseAddress_Garbage()
    {
        if (SkipIfUnavailable()) return;
        using var dac14 = GetSosDac14();
        if (dac14 is null) { Output?.WriteLine("ISOSDacInterface14 not supported — skipping"); return; }

        HResult hr = dac14.GetStaticBaseAddress(GarbageAddr, out ulong nonGC, out ulong gc);
        Output?.WriteLine($"GetStaticBaseAddress(garbage=0x{GarbageAddr:X}): hr={hr}, nonGC=0x{nonGC:X}, gc=0x{gc:X}");
    }

    [Fact]
    public void GetStaticBaseAddress_MaxAddr()
    {
        if (SkipIfUnavailable()) return;
        using var dac14 = GetSosDac14();
        if (dac14 is null) { Output?.WriteLine("ISOSDacInterface14 not supported — skipping"); return; }

        HResult hr = dac14.GetStaticBaseAddress(ulong.MaxValue, out ulong nonGC, out ulong gc);
        Output?.WriteLine($"GetStaticBaseAddress(MaxValue): hr={hr}, nonGC=0x{nonGC:X}, gc=0x{gc:X}");
    }

    [Fact]
    public void GetStaticBaseAddress_SmallAddr()
    {
        if (SkipIfUnavailable()) return;
        using var dac14 = GetSosDac14();
        if (dac14 is null) { Output?.WriteLine("ISOSDacInterface14 not supported — skipping"); return; }

        HResult hr = dac14.GetStaticBaseAddress(SmallAddr, out ulong nonGC, out ulong gc);
        Output?.WriteLine($"GetStaticBaseAddress(0x{SmallAddr:X}): hr={hr}, nonGC=0x{nonGC:X}, gc=0x{gc:X}");
    }

    [Fact]
    public void GetStaticBaseAddress_MisalignedAddr()
    {
        if (SkipIfUnavailable()) return;
        using var dac14 = GetSosDac14();
        if (dac14 is null) { Output?.WriteLine("ISOSDacInterface14 not supported — skipping"); return; }

        HResult hr = dac14.GetStaticBaseAddress(MisalignedAddr, out ulong nonGC, out ulong gc);
        Output?.WriteLine($"GetStaticBaseAddress(misaligned=0x{MisalignedAddr:X}): hr={hr}, nonGC=0x{nonGC:X}, gc=0x{gc:X}");
    }

    [Fact]
    public void GetStaticBaseAddress_ValidObjectMT()
    {
        if (SkipIfUnavailable()) return;
        using var dac14 = GetSosDac14();
        if (dac14 is null) { Output?.WriteLine("ISOSDacInterface14 not supported — skipping"); return; }

        ulong mt = GetObjectMethodTable();
        if (mt == 0) { Output?.WriteLine("No valid MethodTable found — skipping"); return; }

        HResult hr = dac14.GetStaticBaseAddress(mt, out ulong nonGC, out ulong gc);
        Output?.WriteLine($"GetStaticBaseAddress(Object MT=0x{mt:X}): hr={hr}, nonGC=0x{nonGC:X}, gc=0x{gc:X}");
        // System.Object typically has no statics, so failure is acceptable
    }

    [Fact]
    public void GetStaticBaseAddress_ValidStringMT()
    {
        if (SkipIfUnavailable()) return;
        using var dac14 = GetSosDac14();
        if (dac14 is null) { Output?.WriteLine("ISOSDacInterface14 not supported — skipping"); return; }

        ulong mt = GetStringMethodTable();
        if (mt == 0) { Output?.WriteLine("No String MethodTable found — skipping"); return; }

        HResult hr = dac14.GetStaticBaseAddress(mt, out ulong nonGC, out ulong gc);
        Output?.WriteLine($"GetStaticBaseAddress(String MT=0x{mt:X}): hr={hr}, nonGC=0x{nonGC:X}, gc=0x{gc:X}");
    }

    [Fact]
    public void GetStaticBaseAddress_ValidFirstMT()
    {
        if (SkipIfUnavailable()) return;
        using var dac14 = GetSosDac14();
        if (dac14 is null) { Output?.WriteLine("ISOSDacInterface14 not supported — skipping"); return; }

        ulong mt = GetFirstMethodTable();
        if (mt == 0) { Output?.WriteLine("No MethodTable found — skipping"); return; }

        HResult hr = dac14.GetStaticBaseAddress(mt, out ulong nonGC, out ulong gc);
        Output?.WriteLine($"GetStaticBaseAddress(firstMT=0x{mt:X}): hr={hr}, nonGC=0x{nonGC:X}, gc=0x{gc:X}");
    }

    // ====================================================================
    // GetThreadStaticBaseAddress
    // ====================================================================

    [Fact]
    public void GetThreadStaticBaseAddress_ZeroMT_ZeroThread()
    {
        if (SkipIfUnavailable()) return;
        using var dac14 = GetSosDac14();
        if (dac14 is null) { Output?.WriteLine("ISOSDacInterface14 not supported — skipping"); return; }

        HResult hr = dac14.GetThreadStaticBaseAddress(0, 0, out ulong nonGC, out ulong gc);
        Output?.WriteLine($"GetThreadStaticBaseAddress(0, 0): hr={hr}, nonGC=0x{nonGC:X}, gc=0x{gc:X}");
    }

    [Fact]
    public void GetThreadStaticBaseAddress_GarbageMT_ZeroThread()
    {
        if (SkipIfUnavailable()) return;
        using var dac14 = GetSosDac14();
        if (dac14 is null) { Output?.WriteLine("ISOSDacInterface14 not supported — skipping"); return; }

        HResult hr = dac14.GetThreadStaticBaseAddress(GarbageAddr, 0, out ulong nonGC, out ulong gc);
        Output?.WriteLine($"GetThreadStaticBaseAddress(garbage, 0): hr={hr}, nonGC=0x{nonGC:X}, gc=0x{gc:X}");
    }

    [Fact]
    public void GetThreadStaticBaseAddress_ZeroMT_GarbageThread()
    {
        if (SkipIfUnavailable()) return;
        using var dac14 = GetSosDac14();
        if (dac14 is null) { Output?.WriteLine("ISOSDacInterface14 not supported — skipping"); return; }

        HResult hr = dac14.GetThreadStaticBaseAddress(0, GarbageAddr, out ulong nonGC, out ulong gc);
        Output?.WriteLine($"GetThreadStaticBaseAddress(0, garbage): hr={hr}, nonGC=0x{nonGC:X}, gc=0x{gc:X}");
    }

    [Fact]
    public void GetThreadStaticBaseAddress_GarbageMT_GarbageThread()
    {
        if (SkipIfUnavailable()) return;
        using var dac14 = GetSosDac14();
        if (dac14 is null) { Output?.WriteLine("ISOSDacInterface14 not supported — skipping"); return; }

        HResult hr = dac14.GetThreadStaticBaseAddress(GarbageAddr, GarbageAddr, out ulong nonGC, out ulong gc);
        Output?.WriteLine($"GetThreadStaticBaseAddress(garbage, garbage): hr={hr}, nonGC=0x{nonGC:X}, gc=0x{gc:X}");
    }

    [Fact]
    public void GetThreadStaticBaseAddress_MaxMT_MaxThread()
    {
        if (SkipIfUnavailable()) return;
        using var dac14 = GetSosDac14();
        if (dac14 is null) { Output?.WriteLine("ISOSDacInterface14 not supported — skipping"); return; }

        HResult hr = dac14.GetThreadStaticBaseAddress(ulong.MaxValue, ulong.MaxValue, out ulong nonGC, out ulong gc);
        Output?.WriteLine($"GetThreadStaticBaseAddress(MaxValue, MaxValue): hr={hr}, nonGC=0x{nonGC:X}, gc=0x{gc:X}");
    }

    [Fact]
    public void GetThreadStaticBaseAddress_ValidMT_ZeroThread()
    {
        if (SkipIfUnavailable()) return;
        using var dac14 = GetSosDac14();
        if (dac14 is null) { Output?.WriteLine("ISOSDacInterface14 not supported — skipping"); return; }

        ulong mt = GetObjectMethodTable();
        if (mt == 0) { Output?.WriteLine("No valid MethodTable — skipping"); return; }

        HResult hr = dac14.GetThreadStaticBaseAddress(mt, 0, out ulong nonGC, out ulong gc);
        Output?.WriteLine($"GetThreadStaticBaseAddress(ObjectMT=0x{mt:X}, 0): hr={hr}, nonGC=0x{nonGC:X}, gc=0x{gc:X}");
    }

    [Fact]
    public void GetThreadStaticBaseAddress_ZeroMT_ValidThread()
    {
        if (SkipIfUnavailable()) return;
        using var dac14 = GetSosDac14();
        if (dac14 is null) { Output?.WriteLine("ISOSDacInterface14 not supported — skipping"); return; }

        ulong thread = GetFirstThread();
        if (thread == 0) { Output?.WriteLine("No thread found — skipping"); return; }

        HResult hr = dac14.GetThreadStaticBaseAddress(0, thread, out ulong nonGC, out ulong gc);
        Output?.WriteLine($"GetThreadStaticBaseAddress(0, thread=0x{thread:X}): hr={hr}, nonGC=0x{nonGC:X}, gc=0x{gc:X}");
    }

    [Fact]
    public void GetThreadStaticBaseAddress_ValidMT_ValidThread()
    {
        if (SkipIfUnavailable()) return;
        using var dac14 = GetSosDac14();
        if (dac14 is null) { Output?.WriteLine("ISOSDacInterface14 not supported — skipping"); return; }

        ulong mt = GetObjectMethodTable();
        ulong thread = GetFirstThread();
        if (mt == 0 || thread == 0) { Output?.WriteLine($"MT=0x{mt:X}, thread=0x{thread:X} — skipping"); return; }

        HResult hr = dac14.GetThreadStaticBaseAddress(mt, thread, out ulong nonGC, out ulong gc);
        Output?.WriteLine($"GetThreadStaticBaseAddress(ObjectMT=0x{mt:X}, thread=0x{thread:X}): hr={hr}, nonGC=0x{nonGC:X}, gc=0x{gc:X}");
        // System.Object doesn't have thread statics, so failure is expected
    }

    [Fact]
    public void GetThreadStaticBaseAddress_ValidMT_GarbageThread()
    {
        if (SkipIfUnavailable()) return;
        using var dac14 = GetSosDac14();
        if (dac14 is null) { Output?.WriteLine("ISOSDacInterface14 not supported — skipping"); return; }

        ulong mt = GetObjectMethodTable();
        if (mt == 0) { Output?.WriteLine("No valid MethodTable — skipping"); return; }

        HResult hr = dac14.GetThreadStaticBaseAddress(mt, GarbageAddr, out ulong nonGC, out ulong gc);
        Output?.WriteLine($"GetThreadStaticBaseAddress(ObjectMT=0x{mt:X}, garbage): hr={hr}, nonGC=0x{nonGC:X}, gc=0x{gc:X}");
    }

    [Fact]
    public void GetThreadStaticBaseAddress_GarbageMT_ValidThread()
    {
        if (SkipIfUnavailable()) return;
        using var dac14 = GetSosDac14();
        if (dac14 is null) { Output?.WriteLine("ISOSDacInterface14 not supported — skipping"); return; }

        ulong thread = GetFirstThread();
        if (thread == 0) { Output?.WriteLine("No thread found — skipping"); return; }

        HResult hr = dac14.GetThreadStaticBaseAddress(GarbageAddr, thread, out ulong nonGC, out ulong gc);
        Output?.WriteLine($"GetThreadStaticBaseAddress(garbage, thread=0x{thread:X}): hr={hr}, nonGC=0x{nonGC:X}, gc=0x{gc:X}");
    }

    // ====================================================================
    // GetMethodTableInitializationFlags
    // ====================================================================

    [Fact]
    public void GetMethodTableInitializationFlags_Zero()
    {
        if (SkipIfUnavailable()) return;
        using var dac14 = GetSosDac14();
        if (dac14 is null) { Output?.WriteLine("ISOSDacInterface14 not supported — skipping"); return; }

        HResult hr = dac14.GetMethodTableInitializationFlags(0, out var flags);
        Output?.WriteLine($"GetMethodTableInitializationFlags(0): hr={hr}, flags={flags}");
    }

    [Fact]
    public void GetMethodTableInitializationFlags_Garbage()
    {
        if (SkipIfUnavailable()) return;
        using var dac14 = GetSosDac14();
        if (dac14 is null) { Output?.WriteLine("ISOSDacInterface14 not supported — skipping"); return; }

        HResult hr = dac14.GetMethodTableInitializationFlags(GarbageAddr, out var flags);
        Output?.WriteLine($"GetMethodTableInitializationFlags(garbage=0x{GarbageAddr:X}): hr={hr}, flags={flags}");
    }

    [Fact]
    public void GetMethodTableInitializationFlags_MaxAddr()
    {
        if (SkipIfUnavailable()) return;
        using var dac14 = GetSosDac14();
        if (dac14 is null) { Output?.WriteLine("ISOSDacInterface14 not supported — skipping"); return; }

        HResult hr = dac14.GetMethodTableInitializationFlags(ulong.MaxValue, out var flags);
        Output?.WriteLine($"GetMethodTableInitializationFlags(MaxValue): hr={hr}, flags={flags}");
    }

    [Fact]
    public void GetMethodTableInitializationFlags_SmallAddr()
    {
        if (SkipIfUnavailable()) return;
        using var dac14 = GetSosDac14();
        if (dac14 is null) { Output?.WriteLine("ISOSDacInterface14 not supported — skipping"); return; }

        HResult hr = dac14.GetMethodTableInitializationFlags(SmallAddr, out var flags);
        Output?.WriteLine($"GetMethodTableInitializationFlags(0x{SmallAddr:X}): hr={hr}, flags={flags}");
    }

    [Fact]
    public void GetMethodTableInitializationFlags_MisalignedAddr()
    {
        if (SkipIfUnavailable()) return;
        using var dac14 = GetSosDac14();
        if (dac14 is null) { Output?.WriteLine("ISOSDacInterface14 not supported — skipping"); return; }

        HResult hr = dac14.GetMethodTableInitializationFlags(MisalignedAddr, out var flags);
        Output?.WriteLine($"GetMethodTableInitializationFlags(misaligned=0x{MisalignedAddr:X}): hr={hr}, flags={flags}");
    }

    [Fact]
    public void GetMethodTableInitializationFlags_ValidObjectMT()
    {
        if (SkipIfUnavailable()) return;
        using var dac14 = GetSosDac14();
        if (dac14 is null) { Output?.WriteLine("ISOSDacInterface14 not supported — skipping"); return; }

        ulong mt = GetObjectMethodTable();
        if (mt == 0) { Output?.WriteLine("No valid MethodTable found — skipping"); return; }

        HResult hr = dac14.GetMethodTableInitializationFlags(mt, out var flags);
        Output?.WriteLine($"GetMethodTableInitializationFlags(Object MT=0x{mt:X}): hr={hr}, flags={flags}");

        if (hr.Succeeded)
        {
            // System.Object has no .cctor, so it may report Uninitialized (no init needed)
            // or Initialized. Both are valid.
            Assert.True(flags == MethodTableInitializationFlags.Uninitialized ||
                        flags == MethodTableInitializationFlags.Initialized,
                $"Unexpected flags value: {flags} ({(int)flags})");
            Output?.WriteLine($"System.Object initialization status: {flags}");
        }
    }

    [Fact]
    public void GetMethodTableInitializationFlags_ValidStringMT()
    {
        if (SkipIfUnavailable()) return;
        using var dac14 = GetSosDac14();
        if (dac14 is null) { Output?.WriteLine("ISOSDacInterface14 not supported — skipping"); return; }

        ulong mt = GetStringMethodTable();
        if (mt == 0) { Output?.WriteLine("No String MethodTable found — skipping"); return; }

        HResult hr = dac14.GetMethodTableInitializationFlags(mt, out var flags);
        Output?.WriteLine($"GetMethodTableInitializationFlags(String MT=0x{mt:X}): hr={hr}, flags={flags}");

        if (hr.Succeeded)
        {
            // System.String is always initialized in a running process
            Output?.WriteLine($"System.String initialization: {flags}");
        }
    }

    [Fact]
    public void GetMethodTableInitializationFlags_ValidFirstMT()
    {
        if (SkipIfUnavailable()) return;
        using var dac14 = GetSosDac14();
        if (dac14 is null) { Output?.WriteLine("ISOSDacInterface14 not supported — skipping"); return; }

        ulong mt = GetFirstMethodTable();
        if (mt == 0) { Output?.WriteLine("No MethodTable found — skipping"); return; }

        HResult hr = dac14.GetMethodTableInitializationFlags(mt, out var flags);
        Output?.WriteLine($"GetMethodTableInitializationFlags(firstMT=0x{mt:X}): hr={hr}, flags={flags}");

        if (hr.Succeeded)
        {
            // Should be a valid enum value
            Assert.True(flags == MethodTableInitializationFlags.Uninitialized ||
                        flags == MethodTableInitializationFlags.Initialized,
                $"Unexpected flags value: {flags} ({(int)flags})");
        }
    }

    // ====================================================================
    // Cross-method: GetMethodTableInitializationFlags + GetStaticBaseAddress
    // ====================================================================

    [Fact]
    public void CrossMethod_InitFlags_Then_StaticBase_ValidMT()
    {
        if (SkipIfUnavailable()) return;
        using var dac14 = GetSosDac14();
        if (dac14 is null) { Output?.WriteLine("ISOSDacInterface14 not supported — skipping"); return; }

        ulong mt = GetObjectMethodTable();
        if (mt == 0) { Output?.WriteLine("No valid MethodTable — skipping"); return; }

        HResult hr1 = dac14.GetMethodTableInitializationFlags(mt, out var flags);
        Output?.WriteLine($"GetMethodTableInitializationFlags(0x{mt:X}): hr={hr1}, flags={flags}");

        HResult hr2 = dac14.GetStaticBaseAddress(mt, out ulong nonGC, out ulong gc);
        Output?.WriteLine($"GetStaticBaseAddress(0x{mt:X}): hr={hr2}, nonGC=0x{nonGC:X}, gc=0x{gc:X}");
    }

    // ====================================================================
    // Consistency: repeated calls return same result
    // ====================================================================

    [Fact]
    public void GetStaticBaseAddress_Consistency()
    {
        if (SkipIfUnavailable()) return;
        using var dac14 = GetSosDac14();
        if (dac14 is null) { Output?.WriteLine("ISOSDacInterface14 not supported — skipping"); return; }

        ulong mt = GetObjectMethodTable();
        if (mt == 0) { Output?.WriteLine("No valid MethodTable — skipping"); return; }

        HResult hr1 = dac14.GetStaticBaseAddress(mt, out ulong nonGC1, out ulong gc1);
        HResult hr2 = dac14.GetStaticBaseAddress(mt, out ulong nonGC2, out ulong gc2);
        Output?.WriteLine($"Call 1: hr={hr1}, nonGC=0x{nonGC1:X}, gc=0x{gc1:X}");
        Output?.WriteLine($"Call 2: hr={hr2}, nonGC=0x{nonGC2:X}, gc=0x{gc2:X}");

        Assert.Equal(hr1.Value, hr2.Value);
        if (hr1.Succeeded)
        {
            Assert.Equal(nonGC1, nonGC2);
            Assert.Equal(gc1, gc2);
        }
    }

    [Fact]
    public void GetMethodTableInitializationFlags_Consistency()
    {
        if (SkipIfUnavailable()) return;
        using var dac14 = GetSosDac14();
        if (dac14 is null) { Output?.WriteLine("ISOSDacInterface14 not supported — skipping"); return; }

        ulong mt = GetObjectMethodTable();
        if (mt == 0) { Output?.WriteLine("No valid MethodTable — skipping"); return; }

        HResult hr1 = dac14.GetMethodTableInitializationFlags(mt, out var flags1);
        HResult hr2 = dac14.GetMethodTableInitializationFlags(mt, out var flags2);
        Output?.WriteLine($"Call 1: hr={hr1}, flags={flags1}");
        Output?.WriteLine($"Call 2: hr={hr2}, flags={flags2}");

        Assert.Equal(hr1.Value, hr2.Value);
        if (hr1.Succeeded) Assert.Equal(flags1, flags2);
    }

    // ====================================================================
    // Stress: rapid repeated calls
    // ====================================================================

    [Fact]
    public void GetStaticBaseAddress_RapidCalls()
    {
        if (SkipIfUnavailable()) return;
        using var dac14 = GetSosDac14();
        if (dac14 is null) { Output?.WriteLine("ISOSDacInterface14 not supported — skipping"); return; }

        int successCount = 0, failCount = 0;
        for (int i = 0; i < 50; i++)
        {
            ulong addr = (ulong)(i * 0x1000);
            HResult hr = dac14.GetStaticBaseAddress(addr, out _, out _);
            if (hr.Succeeded) successCount++;
            else failCount++;
        }
        Output?.WriteLine($"GetStaticBaseAddress rapid calls (50 iterations): {successCount} success, {failCount} fail — no crashes");
    }

    [Fact]
    public void GetThreadStaticBaseAddress_RapidCalls()
    {
        if (SkipIfUnavailable()) return;
        using var dac14 = GetSosDac14();
        if (dac14 is null) { Output?.WriteLine("ISOSDacInterface14 not supported — skipping"); return; }

        int successCount = 0, failCount = 0;
        for (int i = 0; i < 50; i++)
        {
            ulong addr = (ulong)(i * 0x1000);
            HResult hr = dac14.GetThreadStaticBaseAddress(addr, addr, out _, out _);
            if (hr.Succeeded) successCount++;
            else failCount++;
        }
        Output?.WriteLine($"GetThreadStaticBaseAddress rapid calls (50 iterations): {successCount} success, {failCount} fail — no crashes");
    }

    [Fact]
    public void GetMethodTableInitializationFlags_RapidCalls()
    {
        if (SkipIfUnavailable()) return;
        using var dac14 = GetSosDac14();
        if (dac14 is null) { Output?.WriteLine("ISOSDacInterface14 not supported — skipping"); return; }

        int successCount = 0, failCount = 0;
        for (int i = 0; i < 50; i++)
        {
            ulong addr = (ulong)(i * 0x1000);
            HResult hr = dac14.GetMethodTableInitializationFlags(addr, out _);
            if (hr.Succeeded) successCount++;
            else failCount++;
        }
        Output?.WriteLine($"GetMethodTableInitializationFlags rapid calls (50 iterations): {successCount} success, {failCount} fail — no crashes");
    }

    // ====================================================================
    // Walk multiple MTs: iterate through several MTs testing all 3 methods
    // ====================================================================

    [Fact]
    public void AllMethods_MultipleMethodTables()
    {
        if (SkipIfUnavailable()) return;
        using var dac14 = GetSosDac14();
        if (dac14 is null) { Output?.WriteLine("ISOSDacInterface14 not supported — skipping"); return; }

        ulong module = GetFirstModule();
        if (module == 0) { Output?.WriteLine("No module found — skipping"); return; }

        ulong thread = GetFirstThread();

        int mtCount = 0;
        for (uint i = 1; i <= 30 && mtCount < 10; i++)
        {
            uint token = 0x06000000 | i;
            HResult hr = Fixture.SosDac.GetMethodDescFromToken(module, token, out ulong md);
            if (!hr.Succeeded || md == 0) continue;

            hr = Fixture.SosDac.GetMethodDescData(md, 0, out var data);
            if (!hr.Succeeded || data.MethodTablePtr == 0) continue;

            ulong mt = data.MethodTablePtr;
            mtCount++;

            HResult hrSB = dac14.GetStaticBaseAddress(mt, out ulong nonGC, out ulong gc);
            HResult hrIF = dac14.GetMethodTableInitializationFlags(mt, out var flags);
            Output?.WriteLine($"MT[{mtCount}]=0x{mt:X}: StaticBase hr={hrSB} (nonGC=0x{nonGC:X},gc=0x{gc:X}), InitFlags hr={hrIF} ({flags})");

            if (thread != 0)
            {
                HResult hrTSB = dac14.GetThreadStaticBaseAddress(mt, thread, out ulong tNonGC, out ulong tGC);
                Output?.WriteLine($"  ThreadStaticBase(thread=0x{thread:X}): hr={hrTSB} (nonGC=0x{tNonGC:X},gc=0x{tGC:X})");
            }
        }

        Output?.WriteLine($"Tested {mtCount} MethodTables — no crashes");
        Assert.True(mtCount > 0, "Should have found at least one MethodTable to test");
    }
}
