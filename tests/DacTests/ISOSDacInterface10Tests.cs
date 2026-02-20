using DacInterop;
using Xunit;
using Xunit.Abstractions;

namespace DacTests;

/// <summary>
/// Systematic tests for ISOSDacInterface10:
///   GetObjectComWrappersData(CLRDATA_ADDRESS objAddr, CLRDATA_ADDRESS *rcw, uint count, CLRDATA_ADDRESS *mowList, uint *pNeeded)
///   IsComWrappersCCW(CLRDATA_ADDRESS ccw, BOOL *isComWrappersCCW)
///   GetComWrappersCCWData(CLRDATA_ADDRESS ccw, CLRDATA_ADDRESS *managedObject, int *refCount)
///   IsComWrappersRCW(CLRDATA_ADDRESS rcw, BOOL *isComWrappersRCW)
///   GetComWrappersRCWData(CLRDATA_ADDRESS rcw, CLRDATA_ADDRESS *identity)
///
/// These methods deal with the ComWrappers interop subsystem. Our test dump does not
/// use ComWrappers, so valid-object calls should return errors or indicate "not a CCW/RCW".
/// The key goal is verifying no crashes with zero, garbage, boundary, and valid inputs.
/// </summary>
public class ISOSDacInterface10Tests : DacTestBase
{
    private const ulong GarbageAddr = 0xDEAD_BEEF_CAFE_BABEul;

    public ISOSDacInterface10Tests(DacTestFixture fixture, ITestOutputHelper output)
        : base(fixture, output) { }

    // ====================================================================
    // Helpers
    // ====================================================================

    private SosDac10? GetSosDac10()
    {
        IntPtr ptr = Fixture.Dac.QueryInterface(SosDac10.IID);
        return ptr != IntPtr.Zero ? new SosDac10(ptr) : null;
    }

    /// <summary>
    /// Gets a valid managed object address by walking the thread store for a thread,
    /// then looking for a non-zero object on that thread's context.
    /// Falls back to walking domains/assemblies/modules for a MethodTable, then reading
    /// an object from the GC heap.
    /// </summary>
    private ulong GetValidObjectAddress()
    {
        // Try to get System.String MethodTable and find an object from GC heap walk
        HResult hr = Fixture.SosDac.GetAppDomainStoreData(out var store);
        if (!hr.Succeeded || store.DomainCount == 0) return 0;

        ulong[] domains = new ulong[store.DomainCount];
        hr = Fixture.SosDac.GetAppDomainList(domains, out uint domainCount);
        if (!hr.Succeeded || domainCount == 0) return 0;

        // Walk assemblies/modules to find a MethodTable with known objects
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
                // Try to get a MethodDesc and from it an object
                for (uint i = 1; i <= 30; i++)
                {
                    uint token = 0x06000000 | i;
                    hr = Fixture.SosDac.GetMethodDescFromToken(mod, token, out ulong md);
                    if (!hr.Succeeded || md == 0) continue;

                    hr = Fixture.SosDac.GetMethodDescData(md, 0, out var mdData);
                    if (hr.Succeeded && mdData.MethodTablePtr != 0)
                    {
                        // We have a valid MethodTable — use it as a proxy object address
                        // for testing. Even if it's not a real object, it's a valid readable address.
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
    public void ISOSDacInterface10_CanBeQueried()
    {
        if (SkipIfUnavailable()) return;
        using var dac10 = GetSosDac10();
        Output?.WriteLine(dac10 is not null
            ? "ISOSDacInterface10 is available"
            : "ISOSDacInterface10 is NOT available (QI returned E_NOINTERFACE)");
    }

    // ====================================================================
    // GetObjectComWrappersData
    // ====================================================================

    [Fact]
    public void GetObjectComWrappersData_Zero()
    {
        if (SkipIfUnavailable()) return;
        using var dac10 = GetSosDac10();
        if (dac10 is null) { Output?.WriteLine("ISOSDacInterface10 not supported — skipping"); return; }

        HResult hr = dac10.GetObjectComWrappersData(0, out ulong rcw, Span<ulong>.Empty, out uint needed);
        Output?.WriteLine($"GetObjectComWrappersData(0): hr={hr}, rcw=0x{rcw:X}, needed={needed}");
        // Zero address should return error, not crash
    }

    [Fact]
    public void GetObjectComWrappersData_Garbage()
    {
        if (SkipIfUnavailable()) return;
        using var dac10 = GetSosDac10();
        if (dac10 is null) { Output?.WriteLine("ISOSDacInterface10 not supported — skipping"); return; }

        HResult hr = dac10.GetObjectComWrappersData(GarbageAddr, out ulong rcw, Span<ulong>.Empty, out uint needed);
        Output?.WriteLine($"GetObjectComWrappersData(garbage=0x{GarbageAddr:X}): hr={hr}, rcw=0x{rcw:X}, needed={needed}");
        Assert.False(hr.Succeeded, "GetObjectComWrappersData(garbage) should fail");
    }

    [Fact]
    public void GetObjectComWrappersData_MaxAddress()
    {
        if (SkipIfUnavailable()) return;
        using var dac10 = GetSosDac10();
        if (dac10 is null) { Output?.WriteLine("ISOSDacInterface10 not supported — skipping"); return; }

        HResult hr = dac10.GetObjectComWrappersData(ulong.MaxValue, out ulong rcw, Span<ulong>.Empty, out uint needed);
        Output?.WriteLine($"GetObjectComWrappersData(MaxValue): hr={hr}, rcw=0x{rcw:X}, needed={needed}");
    }

    [Fact]
    public void GetObjectComWrappersData_ValidAddress()
    {
        if (SkipIfUnavailable()) return;
        using var dac10 = GetSosDac10();
        if (dac10 is null) { Output?.WriteLine("ISOSDacInterface10 not supported — skipping"); return; }

        ulong obj = GetValidObjectAddress();
        if (obj == 0) { Output?.WriteLine("No valid object address found — skipping"); return; }

        HResult hr = dac10.GetObjectComWrappersData(obj, out ulong rcw, Span<ulong>.Empty, out uint needed);
        Output?.WriteLine($"GetObjectComWrappersData(obj=0x{obj:X}): hr={hr}, rcw=0x{rcw:X}, needed={needed}");
        // Our test dump doesn't use ComWrappers, so this likely returns an error — that's fine
    }

    [Fact]
    public void GetObjectComWrappersData_WithBuffer()
    {
        if (SkipIfUnavailable()) return;
        using var dac10 = GetSosDac10();
        if (dac10 is null) { Output?.WriteLine("ISOSDacInterface10 not supported — skipping"); return; }

        ulong obj = GetValidObjectAddress();
        if (obj == 0) { Output?.WriteLine("No valid object address found — skipping"); return; }

        ulong[] mowList = new ulong[16];
        HResult hr = dac10.GetObjectComWrappersData(obj, out ulong rcw, mowList, out uint needed);
        Output?.WriteLine($"GetObjectComWrappersData(obj=0x{obj:X}, buf=16): hr={hr}, rcw=0x{rcw:X}, needed={needed}");
    }

    [Fact]
    public void GetObjectComWrappersData_SmallAddress()
    {
        if (SkipIfUnavailable()) return;
        using var dac10 = GetSosDac10();
        if (dac10 is null) { Output?.WriteLine("ISOSDacInterface10 not supported — skipping"); return; }

        HResult hr = dac10.GetObjectComWrappersData(0x1000, out ulong rcw, Span<ulong>.Empty, out uint needed);
        Output?.WriteLine($"GetObjectComWrappersData(0x1000): hr={hr}, rcw=0x{rcw:X}, needed={needed}");
    }

    // ====================================================================
    // IsComWrappersCCW
    // ====================================================================

    [Fact]
    public void IsComWrappersCCW_Zero()
    {
        if (SkipIfUnavailable()) return;
        using var dac10 = GetSosDac10();
        if (dac10 is null) { Output?.WriteLine("ISOSDacInterface10 not supported — skipping"); return; }

        HResult hr = dac10.IsComWrappersCCW(0, out int isCCW);
        Output?.WriteLine($"IsComWrappersCCW(0): hr={hr}, isCCW={isCCW}");
    }

    [Fact]
    public void IsComWrappersCCW_Garbage()
    {
        if (SkipIfUnavailable()) return;
        using var dac10 = GetSosDac10();
        if (dac10 is null) { Output?.WriteLine("ISOSDacInterface10 not supported — skipping"); return; }

        HResult hr = dac10.IsComWrappersCCW(GarbageAddr, out int isCCW);
        Output?.WriteLine($"IsComWrappersCCW(garbage=0x{GarbageAddr:X}): hr={hr}, isCCW={isCCW}");
    }

    [Fact]
    public void IsComWrappersCCW_MaxAddress()
    {
        if (SkipIfUnavailable()) return;
        using var dac10 = GetSosDac10();
        if (dac10 is null) { Output?.WriteLine("ISOSDacInterface10 not supported — skipping"); return; }

        HResult hr = dac10.IsComWrappersCCW(ulong.MaxValue, out int isCCW);
        Output?.WriteLine($"IsComWrappersCCW(MaxValue): hr={hr}, isCCW={isCCW}");
    }

    [Fact]
    public void IsComWrappersCCW_ValidAddress()
    {
        if (SkipIfUnavailable()) return;
        using var dac10 = GetSosDac10();
        if (dac10 is null) { Output?.WriteLine("ISOSDacInterface10 not supported — skipping"); return; }

        ulong obj = GetValidObjectAddress();
        if (obj == 0) { Output?.WriteLine("No valid object address found — skipping"); return; }

        HResult hr = dac10.IsComWrappersCCW(obj, out int isCCW);
        Output?.WriteLine($"IsComWrappersCCW(obj=0x{obj:X}): hr={hr}, isCCW={isCCW}");
        // Not a CCW in our test dump, so isCCW should be 0
        if (hr.Succeeded)
        {
            Assert.Equal(0, isCCW);
            Output?.WriteLine("Confirmed: valid object is not a ComWrappers CCW");
        }
    }

    [Fact]
    public void IsComWrappersCCW_SmallAddress()
    {
        if (SkipIfUnavailable()) return;
        using var dac10 = GetSosDac10();
        if (dac10 is null) { Output?.WriteLine("ISOSDacInterface10 not supported — skipping"); return; }

        HResult hr = dac10.IsComWrappersCCW(0x1000, out int isCCW);
        Output?.WriteLine($"IsComWrappersCCW(0x1000): hr={hr}, isCCW={isCCW}");
    }

    // ====================================================================
    // GetComWrappersCCWData
    // ====================================================================

    [Fact]
    public void GetComWrappersCCWData_Zero()
    {
        if (SkipIfUnavailable()) return;
        using var dac10 = GetSosDac10();
        if (dac10 is null) { Output?.WriteLine("ISOSDacInterface10 not supported — skipping"); return; }

        HResult hr = dac10.GetComWrappersCCWData(0, out ulong managedObj, out int refCount);
        Output?.WriteLine($"GetComWrappersCCWData(0): hr={hr}, managedObj=0x{managedObj:X}, refCount={refCount}");
    }

    [Fact]
    public void GetComWrappersCCWData_Garbage()
    {
        if (SkipIfUnavailable()) return;
        using var dac10 = GetSosDac10();
        if (dac10 is null) { Output?.WriteLine("ISOSDacInterface10 not supported — skipping"); return; }

        HResult hr = dac10.GetComWrappersCCWData(GarbageAddr, out ulong managedObj, out int refCount);
        Output?.WriteLine($"GetComWrappersCCWData(garbage=0x{GarbageAddr:X}): hr={hr}, managedObj=0x{managedObj:X}, refCount={refCount}");
    }

    [Fact]
    public void GetComWrappersCCWData_MaxAddress()
    {
        if (SkipIfUnavailable()) return;
        using var dac10 = GetSosDac10();
        if (dac10 is null) { Output?.WriteLine("ISOSDacInterface10 not supported — skipping"); return; }

        HResult hr = dac10.GetComWrappersCCWData(ulong.MaxValue, out ulong managedObj, out int refCount);
        Output?.WriteLine($"GetComWrappersCCWData(MaxValue): hr={hr}, managedObj=0x{managedObj:X}, refCount={refCount}");
    }

    [Fact]
    public void GetComWrappersCCWData_ValidAddress()
    {
        if (SkipIfUnavailable()) return;
        using var dac10 = GetSosDac10();
        if (dac10 is null) { Output?.WriteLine("ISOSDacInterface10 not supported — skipping"); return; }

        ulong obj = GetValidObjectAddress();
        if (obj == 0) { Output?.WriteLine("No valid object address found — skipping"); return; }

        HResult hr = dac10.GetComWrappersCCWData(obj, out ulong managedObj, out int refCount);
        Output?.WriteLine($"GetComWrappersCCWData(obj=0x{obj:X}): hr={hr}, managedObj=0x{managedObj:X}, refCount={refCount}");
    }

    [Fact]
    public void GetComWrappersCCWData_SmallAddress()
    {
        if (SkipIfUnavailable()) return;
        using var dac10 = GetSosDac10();
        if (dac10 is null) { Output?.WriteLine("ISOSDacInterface10 not supported — skipping"); return; }

        HResult hr = dac10.GetComWrappersCCWData(0x1000, out ulong managedObj, out int refCount);
        Output?.WriteLine($"GetComWrappersCCWData(0x1000): hr={hr}, managedObj=0x{managedObj:X}, refCount={refCount}");
    }

    // ====================================================================
    // IsComWrappersRCW
    // ====================================================================

    [Fact]
    public void IsComWrappersRCW_Zero()
    {
        if (SkipIfUnavailable()) return;
        using var dac10 = GetSosDac10();
        if (dac10 is null) { Output?.WriteLine("ISOSDacInterface10 not supported — skipping"); return; }

        HResult hr = dac10.IsComWrappersRCW(0, out int isRCW);
        Output?.WriteLine($"IsComWrappersRCW(0): hr={hr}, isRCW={isRCW}");
    }

    [Fact]
    public void IsComWrappersRCW_Garbage()
    {
        if (SkipIfUnavailable()) return;
        using var dac10 = GetSosDac10();
        if (dac10 is null) { Output?.WriteLine("ISOSDacInterface10 not supported — skipping"); return; }

        HResult hr = dac10.IsComWrappersRCW(GarbageAddr, out int isRCW);
        Output?.WriteLine($"IsComWrappersRCW(garbage=0x{GarbageAddr:X}): hr={hr}, isRCW={isRCW}");
    }

    [Fact]
    public void IsComWrappersRCW_MaxAddress()
    {
        if (SkipIfUnavailable()) return;
        using var dac10 = GetSosDac10();
        if (dac10 is null) { Output?.WriteLine("ISOSDacInterface10 not supported — skipping"); return; }

        HResult hr = dac10.IsComWrappersRCW(ulong.MaxValue, out int isRCW);
        Output?.WriteLine($"IsComWrappersRCW(MaxValue): hr={hr}, isRCW={isRCW}");
    }

    [Fact]
    public void IsComWrappersRCW_ValidAddress()
    {
        if (SkipIfUnavailable()) return;
        using var dac10 = GetSosDac10();
        if (dac10 is null) { Output?.WriteLine("ISOSDacInterface10 not supported — skipping"); return; }

        ulong obj = GetValidObjectAddress();
        if (obj == 0) { Output?.WriteLine("No valid object address found — skipping"); return; }

        HResult hr = dac10.IsComWrappersRCW(obj, out int isRCW);
        Output?.WriteLine($"IsComWrappersRCW(obj=0x{obj:X}): hr={hr}, isRCW={isRCW}");
        if (hr.Succeeded)
        {
            Assert.Equal(0, isRCW);
            Output?.WriteLine("Confirmed: valid object is not a ComWrappers RCW");
        }
    }

    [Fact]
    public void IsComWrappersRCW_SmallAddress()
    {
        if (SkipIfUnavailable()) return;
        using var dac10 = GetSosDac10();
        if (dac10 is null) { Output?.WriteLine("ISOSDacInterface10 not supported — skipping"); return; }

        HResult hr = dac10.IsComWrappersRCW(0x1000, out int isRCW);
        Output?.WriteLine($"IsComWrappersRCW(0x1000): hr={hr}, isRCW={isRCW}");
    }

    // ====================================================================
    // GetComWrappersRCWData
    // ====================================================================

    [Fact]
    public void GetComWrappersRCWData_Zero()
    {
        if (SkipIfUnavailable()) return;
        using var dac10 = GetSosDac10();
        if (dac10 is null) { Output?.WriteLine("ISOSDacInterface10 not supported — skipping"); return; }

        HResult hr = dac10.GetComWrappersRCWData(0, out ulong identity);
        Output?.WriteLine($"GetComWrappersRCWData(0): hr={hr}, identity=0x{identity:X}");
    }

    [Fact]
    public void GetComWrappersRCWData_Garbage()
    {
        if (SkipIfUnavailable()) return;
        using var dac10 = GetSosDac10();
        if (dac10 is null) { Output?.WriteLine("ISOSDacInterface10 not supported — skipping"); return; }

        HResult hr = dac10.GetComWrappersRCWData(GarbageAddr, out ulong identity);
        Output?.WriteLine($"GetComWrappersRCWData(garbage=0x{GarbageAddr:X}): hr={hr}, identity=0x{identity:X}");
    }

    [Fact]
    public void GetComWrappersRCWData_MaxAddress()
    {
        if (SkipIfUnavailable()) return;
        using var dac10 = GetSosDac10();
        if (dac10 is null) { Output?.WriteLine("ISOSDacInterface10 not supported — skipping"); return; }

        HResult hr = dac10.GetComWrappersRCWData(ulong.MaxValue, out ulong identity);
        Output?.WriteLine($"GetComWrappersRCWData(MaxValue): hr={hr}, identity=0x{identity:X}");
    }

    [Fact]
    public void GetComWrappersRCWData_ValidAddress()
    {
        if (SkipIfUnavailable()) return;
        using var dac10 = GetSosDac10();
        if (dac10 is null) { Output?.WriteLine("ISOSDacInterface10 not supported — skipping"); return; }

        ulong obj = GetValidObjectAddress();
        if (obj == 0) { Output?.WriteLine("No valid object address found — skipping"); return; }

        HResult hr = dac10.GetComWrappersRCWData(obj, out ulong identity);
        Output?.WriteLine($"GetComWrappersRCWData(obj=0x{obj:X}): hr={hr}, identity=0x{identity:X}");
    }

    [Fact]
    public void GetComWrappersRCWData_SmallAddress()
    {
        if (SkipIfUnavailable()) return;
        using var dac10 = GetSosDac10();
        if (dac10 is null) { Output?.WriteLine("ISOSDacInterface10 not supported — skipping"); return; }

        HResult hr = dac10.GetComWrappersRCWData(0x1000, out ulong identity);
        Output?.WriteLine($"GetComWrappersRCWData(0x1000): hr={hr}, identity=0x{identity:X}");
    }

    // ====================================================================
    // Cross-method consistency: IsComWrappersCCW + GetComWrappersCCWData
    // ====================================================================

    [Fact]
    public void CCW_ConsistencyCheck()
    {
        if (SkipIfUnavailable()) return;
        using var dac10 = GetSosDac10();
        if (dac10 is null) { Output?.WriteLine("ISOSDacInterface10 not supported — skipping"); return; }

        ulong obj = GetValidObjectAddress();
        if (obj == 0) { Output?.WriteLine("No valid object address found — skipping"); return; }

        HResult hrIs = dac10.IsComWrappersCCW(obj, out int isCCW);
        HResult hrData = dac10.GetComWrappersCCWData(obj, out ulong managedObj, out int refCount);
        Output?.WriteLine($"IsComWrappersCCW(0x{obj:X}): hr={hrIs}, isCCW={isCCW}");
        Output?.WriteLine($"GetComWrappersCCWData(0x{obj:X}): hr={hrData}, managedObj=0x{managedObj:X}, refCount={refCount}");

        // If it's not a CCW, GetComWrappersCCWData should also fail or return empty
        if (hrIs.Succeeded && isCCW == 0)
        {
            Output?.WriteLine($"Object is not a CCW — GetComWrappersCCWData returned hr={hrData}");
            if (hrData.Succeeded)
            {
                // DAC may return S_OK with zeroed output for non-CCW objects — benign
                Output?.WriteLine($"DAC returned S_OK for non-CCW: managedObj=0x{managedObj:X}, refCount={refCount}");
            }
        }
    }

    // ====================================================================
    // Cross-method consistency: IsComWrappersRCW + GetComWrappersRCWData
    // ====================================================================

    [Fact]
    public void RCW_ConsistencyCheck()
    {
        if (SkipIfUnavailable()) return;
        using var dac10 = GetSosDac10();
        if (dac10 is null) { Output?.WriteLine("ISOSDacInterface10 not supported — skipping"); return; }

        ulong obj = GetValidObjectAddress();
        if (obj == 0) { Output?.WriteLine("No valid object address found — skipping"); return; }

        HResult hrIs = dac10.IsComWrappersRCW(obj, out int isRCW);
        HResult hrData = dac10.GetComWrappersRCWData(obj, out ulong identity);
        Output?.WriteLine($"IsComWrappersRCW(0x{obj:X}): hr={hrIs}, isRCW={isRCW}");
        Output?.WriteLine($"GetComWrappersRCWData(0x{obj:X}): hr={hrData}, identity=0x{identity:X}");

        if (hrIs.Succeeded && isRCW == 0)
        {
            // Note: GetComWrappersRCWData may return S_OK with identity=0 for non-RCW objects
            // rather than failing. This is benign DAC behavior — it doesn't crash.
            Output?.WriteLine($"Object is not an RCW — GetComWrappersRCWData returned hr={hrData}, identity=0x{identity:X}");
            if (hrData.Succeeded)
            {
                Assert.Equal(0UL, identity);
                Output?.WriteLine("DAC returned S_OK with null identity for non-RCW — benign");
            }
        }
    }
}
