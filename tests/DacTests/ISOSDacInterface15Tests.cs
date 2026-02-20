using System.Runtime.InteropServices;
using DacInterop;
using Xunit;
using Xunit.Abstractions;

namespace DacTests;

/// <summary>
/// Systematic tests for ISOSDacInterface15:
///   GetMethodTableSlotEnumerator(CLRDATA_ADDRESS mt, ISOSMethodEnum **enumerator)
///
/// UUID: 7ed81261-52a9-4a23-a358-c3313dea30a8
/// Defined in: runtime/src/coreclr/inc/sospriv.idl
///
/// This method returns a COM enumerator (ISOSMethodEnum) for all method slots in a MethodTable.
/// ISOSMethodEnum : ISOSEnum : IUnknown — with Skip, Reset, GetCount, and Next(count, SOSMethodData[], pNeeded).
/// </summary>
public class ISOSDacInterface15Tests : DacTestBase
{
    private const ulong GarbageAddr = 0xDEAD_BEEF_CAFE_BABEul;
    private const ulong SmallAddr = 0x1000ul;
    private const ulong MisalignedAddr = 0x1001ul;

    public ISOSDacInterface15Tests(DacTestFixture fixture, ITestOutputHelper output)
        : base(fixture, output) { }

    // ====================================================================
    // Helpers
    // ====================================================================

    private SosDac15? GetSosDac15()
    {
        IntPtr ptr = Fixture.Dac.QueryInterface(SosDac15.IID);
        return ptr != IntPtr.Zero ? new SosDac15(ptr) : null;
    }

    /// <summary>Gets System.Object MethodTable from useful globals.</summary>
    private ulong GetObjectMethodTable()
    {
        HResult hr = Fixture.SosDac.GetUsefulGlobals(out var globals);
        return hr.Succeeded ? globals.ObjectMethodTable : 0;
    }

    /// <summary>Gets the String MethodTable from useful globals.</summary>
    private ulong GetStringMethodTable()
    {
        HResult hr = Fixture.SosDac.GetUsefulGlobals(out var globals);
        return hr.Succeeded ? globals.StringMethodTable : 0;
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

    /// <summary>Safely releases a COM interface pointer.</summary>
    private static unsafe void SafeRelease(IntPtr pUnk)
    {
        if (pUnk == IntPtr.Zero) return;
        var vtbl = *(void***)pUnk;
        ((delegate* unmanaged[Stdcall]<IntPtr, int>)vtbl[2])(pUnk);
    }

    /// <summary>
    /// Calls ISOSEnum::GetCount on a returned enum pointer.
    /// VTable: QI(0), AddRef(1), Release(2), Skip(3), Reset(4), GetCount(5)
    /// </summary>
    private static unsafe HResult EnumGetCount(IntPtr pEnum, out uint count)
    {
        count = 0;
        if (pEnum == IntPtr.Zero) return new HResult(HResult.E_POINTER);
        var vtbl = *(void***)pEnum;
        fixed (uint* pCount = &count)
            return new HResult(((delegate* unmanaged[Stdcall]<IntPtr, uint*, int>)vtbl[5])(pEnum, pCount));
    }

    /// <summary>
    /// Calls ISOSEnum::Reset on a returned enum pointer.
    /// VTable slot 4.
    /// </summary>
    private static unsafe HResult EnumReset(IntPtr pEnum)
    {
        if (pEnum == IntPtr.Zero) return new HResult(HResult.E_POINTER);
        var vtbl = *(void***)pEnum;
        return new HResult(((delegate* unmanaged[Stdcall]<IntPtr, int>)vtbl[4])(pEnum));
    }

    /// <summary>
    /// Calls ISOSEnum::Skip on a returned enum pointer.
    /// VTable slot 3.
    /// </summary>
    private static unsafe HResult EnumSkip(IntPtr pEnum, uint count)
    {
        if (pEnum == IntPtr.Zero) return new HResult(HResult.E_POINTER);
        var vtbl = *(void***)pEnum;
        return new HResult(((delegate* unmanaged[Stdcall]<IntPtr, uint, int>)vtbl[3])(pEnum, count));
    }

    /// <summary>
    /// Calls ISOSMethodEnum::Next on a returned enum pointer.
    /// VTable slot 6: Next(uint count, SOSMethodData* handles, uint* pNeeded)
    /// </summary>
    private static unsafe HResult EnumNext(IntPtr pEnum, SOSMethodData[] buffer, out uint needed)
    {
        needed = 0;
        if (pEnum == IntPtr.Zero) return new HResult(HResult.E_POINTER);
        var vtbl = *(void***)pEnum;
        fixed (SOSMethodData* pBuf = buffer)
        fixed (uint* pNeeded = &needed)
            return new HResult(((delegate* unmanaged[Stdcall]<IntPtr, uint, SOSMethodData*, uint*, int>)vtbl[6])(
                pEnum, (uint)buffer.Length, pBuf, pNeeded));
    }

    // ====================================================================
    // Interface availability
    // ====================================================================

    [Fact]
    public void ISOSDacInterface15_CanBeQueried()
    {
        if (SkipIfUnavailable()) return;
        using var dac15 = GetSosDac15();
        Output?.WriteLine(dac15 is not null
            ? "ISOSDacInterface15 is available"
            : "ISOSDacInterface15 is NOT available (QI returned E_NOINTERFACE)");
    }

    // ====================================================================
    // GetMethodTableSlotEnumerator — invalid inputs
    // ====================================================================

    [Fact]
    public void GetMethodTableSlotEnumerator_Zero()
    {
        if (SkipIfUnavailable()) return;
        using var dac15 = GetSosDac15();
        if (dac15 is null) { Output?.WriteLine("ISOSDacInterface15 not supported — skipping"); return; }

        HResult hr = dac15.GetMethodTableSlotEnumerator(0, out IntPtr pEnum);
        Output?.WriteLine($"GetMethodTableSlotEnumerator(0): hr={hr}, pEnum=0x{pEnum:X}");
        if (hr.Succeeded && pEnum != IntPtr.Zero) SafeRelease(pEnum);
    }

    [Fact]
    public void GetMethodTableSlotEnumerator_Garbage()
    {
        if (SkipIfUnavailable()) return;
        using var dac15 = GetSosDac15();
        if (dac15 is null) { Output?.WriteLine("ISOSDacInterface15 not supported — skipping"); return; }

        HResult hr = dac15.GetMethodTableSlotEnumerator(GarbageAddr, out IntPtr pEnum);
        Output?.WriteLine($"GetMethodTableSlotEnumerator(garbage=0x{GarbageAddr:X}): hr={hr}, pEnum=0x{pEnum:X}");
        if (hr.Succeeded && pEnum != IntPtr.Zero) SafeRelease(pEnum);
    }

    [Fact]
    public void GetMethodTableSlotEnumerator_MaxAddr()
    {
        if (SkipIfUnavailable()) return;
        using var dac15 = GetSosDac15();
        if (dac15 is null) { Output?.WriteLine("ISOSDacInterface15 not supported — skipping"); return; }

        HResult hr = dac15.GetMethodTableSlotEnumerator(ulong.MaxValue, out IntPtr pEnum);
        Output?.WriteLine($"GetMethodTableSlotEnumerator(MaxValue): hr={hr}, pEnum=0x{pEnum:X}");
        if (hr.Succeeded && pEnum != IntPtr.Zero) SafeRelease(pEnum);
    }

    [Fact]
    public void GetMethodTableSlotEnumerator_SmallAddr()
    {
        if (SkipIfUnavailable()) return;
        using var dac15 = GetSosDac15();
        if (dac15 is null) { Output?.WriteLine("ISOSDacInterface15 not supported — skipping"); return; }

        HResult hr = dac15.GetMethodTableSlotEnumerator(SmallAddr, out IntPtr pEnum);
        Output?.WriteLine($"GetMethodTableSlotEnumerator(0x{SmallAddr:X}): hr={hr}, pEnum=0x{pEnum:X}");
        if (hr.Succeeded && pEnum != IntPtr.Zero) SafeRelease(pEnum);
    }

    [Fact]
    public void GetMethodTableSlotEnumerator_MisalignedAddr()
    {
        if (SkipIfUnavailable()) return;
        using var dac15 = GetSosDac15();
        if (dac15 is null) { Output?.WriteLine("ISOSDacInterface15 not supported — skipping"); return; }

        HResult hr = dac15.GetMethodTableSlotEnumerator(MisalignedAddr, out IntPtr pEnum);
        Output?.WriteLine($"GetMethodTableSlotEnumerator(misaligned=0x{MisalignedAddr:X}): hr={hr}, pEnum=0x{pEnum:X}");
        if (hr.Succeeded && pEnum != IntPtr.Zero) SafeRelease(pEnum);
    }

    // ====================================================================
    // GetMethodTableSlotEnumerator — valid MTs
    // ====================================================================

    [Fact]
    public void GetMethodTableSlotEnumerator_ValidObjectMT()
    {
        if (SkipIfUnavailable()) return;
        using var dac15 = GetSosDac15();
        if (dac15 is null) { Output?.WriteLine("ISOSDacInterface15 not supported — skipping"); return; }

        ulong mt = GetObjectMethodTable();
        if (mt == 0) { Output?.WriteLine("No valid Object MT — skipping"); return; }

        HResult hr = dac15.GetMethodTableSlotEnumerator(mt, out IntPtr pEnum);
        Output?.WriteLine($"GetMethodTableSlotEnumerator(Object MT=0x{mt:X}): hr={hr}, pEnum=0x{pEnum:X}");

        if (hr.Succeeded && pEnum != IntPtr.Zero)
        {
            try
            {
                HResult hrCount = EnumGetCount(pEnum, out uint count);
                Output?.WriteLine($"  ISOSMethodEnum::GetCount: hr={hrCount}, count={count}");
                // System.Object has a handful of methods (ToString, GetHashCode, Equals, etc.)
                if (hrCount.Succeeded)
                    Assert.True(count > 0, "System.Object should have at least one method slot");
            }
            finally
            {
                SafeRelease(pEnum);
            }
        }
    }

    [Fact]
    public void GetMethodTableSlotEnumerator_ValidStringMT()
    {
        if (SkipIfUnavailable()) return;
        using var dac15 = GetSosDac15();
        if (dac15 is null) { Output?.WriteLine("ISOSDacInterface15 not supported — skipping"); return; }

        ulong mt = GetStringMethodTable();
        if (mt == 0) { Output?.WriteLine("No valid String MT — skipping"); return; }

        HResult hr = dac15.GetMethodTableSlotEnumerator(mt, out IntPtr pEnum);
        Output?.WriteLine($"GetMethodTableSlotEnumerator(String MT=0x{mt:X}): hr={hr}, pEnum=0x{pEnum:X}");

        if (hr.Succeeded && pEnum != IntPtr.Zero)
        {
            try
            {
                HResult hrCount = EnumGetCount(pEnum, out uint count);
                Output?.WriteLine($"  ISOSMethodEnum::GetCount: hr={hrCount}, count={count}");
                // System.String has many methods
                if (hrCount.Succeeded)
                    Assert.True(count > 0, "System.String should have method slots");
            }
            finally
            {
                SafeRelease(pEnum);
            }
        }
    }

    [Fact]
    public void GetMethodTableSlotEnumerator_ValidFirstMT()
    {
        if (SkipIfUnavailable()) return;
        using var dac15 = GetSosDac15();
        if (dac15 is null) { Output?.WriteLine("ISOSDacInterface15 not supported — skipping"); return; }

        ulong mt = GetFirstMethodTable();
        if (mt == 0) { Output?.WriteLine("No MethodTable found — skipping"); return; }

        HResult hr = dac15.GetMethodTableSlotEnumerator(mt, out IntPtr pEnum);
        Output?.WriteLine($"GetMethodTableSlotEnumerator(firstMT=0x{mt:X}): hr={hr}, pEnum=0x{pEnum:X}");

        if (hr.Succeeded && pEnum != IntPtr.Zero)
        {
            try
            {
                EnumGetCount(pEnum, out uint count);
                Output?.WriteLine($"  GetCount={count}");
            }
            finally
            {
                SafeRelease(pEnum);
            }
        }
    }

    // ====================================================================
    // ISOSMethodEnum::Next — enumerate method data
    // ====================================================================

    [Fact]
    public void EnumerateMethodSlots_ObjectMT()
    {
        if (SkipIfUnavailable()) return;
        using var dac15 = GetSosDac15();
        if (dac15 is null) { Output?.WriteLine("ISOSDacInterface15 not supported — skipping"); return; }

        ulong mt = GetObjectMethodTable();
        if (mt == 0) { Output?.WriteLine("No valid Object MT — skipping"); return; }

        HResult hr = dac15.GetMethodTableSlotEnumerator(mt, out IntPtr pEnum);
        if (!hr.Succeeded || pEnum == IntPtr.Zero)
        {
            Output?.WriteLine($"GetMethodTableSlotEnumerator failed: hr={hr}");
            return;
        }

        try
        {
            EnumGetCount(pEnum, out uint count);
            Output?.WriteLine($"Object MT=0x{mt:X}: {count} method slots");

            // Enumerate one at a time
            int enumerated = 0;
            SOSMethodData[] buf = new SOSMethodData[1];
            while (true)
            {
                HResult hrNext = EnumNext(pEnum, buf, out uint needed);
                if (!hrNext.Succeeded || needed == 0) break;

                var m = buf[0];
                Output?.WriteLine($"  [{enumerated}] MD=0x{m.MethodDesc:X} EP=0x{m.Entrypoint:X} DefMT=0x{m.DefiningMethodTable:X} Mod=0x{m.DefiningModule:X} Token=0x{m.Token:X8} Slot={m.Slot}");
                enumerated++;
                if (enumerated > 200) break; // safety cap
            }
            Output?.WriteLine($"Enumerated {enumerated} methods (expected {count})");
            Assert.Equal((int)count, enumerated);
        }
        finally
        {
            SafeRelease(pEnum);
        }
    }

    [Fact]
    public void EnumerateMethodSlots_BatchNext()
    {
        if (SkipIfUnavailable()) return;
        using var dac15 = GetSosDac15();
        if (dac15 is null) { Output?.WriteLine("ISOSDacInterface15 not supported — skipping"); return; }

        ulong mt = GetObjectMethodTable();
        if (mt == 0) { Output?.WriteLine("No valid Object MT — skipping"); return; }

        HResult hr = dac15.GetMethodTableSlotEnumerator(mt, out IntPtr pEnum);
        if (!hr.Succeeded || pEnum == IntPtr.Zero)
        {
            Output?.WriteLine($"GetMethodTableSlotEnumerator failed: hr={hr}");
            return;
        }

        try
        {
            EnumGetCount(pEnum, out uint count);

            // Batch enumerate — request all at once
            SOSMethodData[] buf = new SOSMethodData[Math.Max(count, 1)];
            HResult hrNext = EnumNext(pEnum, buf, out uint needed);
            Output?.WriteLine($"Batch Next({buf.Length}): hr={hrNext}, needed={needed}");

            if (hrNext.Succeeded)
            {
                Assert.Equal(count, needed);
                for (int i = 0; i < (int)needed && i < 10; i++)
                {
                    var m = buf[i];
                    Output?.WriteLine($"  [{i}] MD=0x{m.MethodDesc:X} Token=0x{m.Token:X8} Slot={m.Slot}");
                }
                if (needed > 10) Output?.WriteLine($"  ... ({needed - 10} more)");
            }
        }
        finally
        {
            SafeRelease(pEnum);
        }
    }

    // ====================================================================
    // ISOSMethodEnum::Reset
    // ====================================================================

    [Fact]
    public void EnumReset_AllowsReenumeration()
    {
        if (SkipIfUnavailable()) return;
        using var dac15 = GetSosDac15();
        if (dac15 is null) { Output?.WriteLine("ISOSDacInterface15 not supported — skipping"); return; }

        ulong mt = GetObjectMethodTable();
        if (mt == 0) { Output?.WriteLine("No valid Object MT — skipping"); return; }

        HResult hr = dac15.GetMethodTableSlotEnumerator(mt, out IntPtr pEnum);
        if (!hr.Succeeded || pEnum == IntPtr.Zero)
        {
            Output?.WriteLine($"GetMethodTableSlotEnumerator failed: hr={hr}");
            return;
        }

        try
        {
            EnumGetCount(pEnum, out uint count);
            if (count == 0) { Output?.WriteLine("No methods — skipping"); return; }

            // Enumerate all
            SOSMethodData[] buf = new SOSMethodData[count];
            EnumNext(pEnum, buf, out uint needed1);
            Output?.WriteLine($"First pass: enumerated {needed1}");

            // Next should now return 0 (exhausted)
            SOSMethodData[] buf2 = new SOSMethodData[1];
            EnumNext(pEnum, buf2, out uint neededAfterExhaust);
            Output?.WriteLine($"After exhaustion: needed={neededAfterExhaust}");

            // Reset
            HResult hrReset = EnumReset(pEnum);
            Output?.WriteLine($"Reset: hr={hrReset}");

            // Enumerate again
            SOSMethodData[] buf3 = new SOSMethodData[count];
            EnumNext(pEnum, buf3, out uint needed2);
            Output?.WriteLine($"Second pass: enumerated {needed2}");
            Assert.Equal(needed1, needed2);

            // First method should be the same
            if (needed1 > 0 && needed2 > 0)
            {
                Assert.Equal(buf[0].MethodDesc, buf3[0].MethodDesc);
                Assert.Equal(buf[0].Token, buf3[0].Token);
                Output?.WriteLine("First method matches after Reset — consistent");
            }
        }
        finally
        {
            SafeRelease(pEnum);
        }
    }

    // ====================================================================
    // ISOSMethodEnum::Skip
    // ====================================================================

    [Fact]
    public void EnumSkip_SkipsCorrectly()
    {
        if (SkipIfUnavailable()) return;
        using var dac15 = GetSosDac15();
        if (dac15 is null) { Output?.WriteLine("ISOSDacInterface15 not supported — skipping"); return; }

        ulong mt = GetObjectMethodTable();
        if (mt == 0) { Output?.WriteLine("No valid Object MT — skipping"); return; }

        HResult hr = dac15.GetMethodTableSlotEnumerator(mt, out IntPtr pEnum);
        if (!hr.Succeeded || pEnum == IntPtr.Zero)
        {
            Output?.WriteLine($"GetMethodTableSlotEnumerator failed: hr={hr}");
            return;
        }

        try
        {
            EnumGetCount(pEnum, out uint count);
            if (count < 2) { Output?.WriteLine($"Count={count}, need >=2 to test skip — skipping"); return; }

            // Get first method
            SOSMethodData[] buf = new SOSMethodData[1];
            EnumNext(pEnum, buf, out _);
            var firstMethod = buf[0];

            // Get second method
            EnumNext(pEnum, buf, out _);
            var secondMethod = buf[0];
            Output?.WriteLine($"Method[0] MD=0x{firstMethod.MethodDesc:X}, Method[1] MD=0x{secondMethod.MethodDesc:X}");

            // Reset, skip 1, get next — should be the second method
            EnumReset(pEnum);
            HResult hrSkip = EnumSkip(pEnum, 1);
            Output?.WriteLine($"Skip(1): hr={hrSkip}");

            EnumNext(pEnum, buf, out _);
            Output?.WriteLine($"After Skip(1), Next: MD=0x{buf[0].MethodDesc:X}");
            Assert.Equal(secondMethod.MethodDesc, buf[0].MethodDesc);
        }
        finally
        {
            SafeRelease(pEnum);
        }
    }

    // ====================================================================
    // Consistency: multiple enumerators from same MT
    // ====================================================================

    [Fact]
    public void TwoEnumerators_SameMT_AreConsistent()
    {
        if (SkipIfUnavailable()) return;
        using var dac15 = GetSosDac15();
        if (dac15 is null) { Output?.WriteLine("ISOSDacInterface15 not supported — skipping"); return; }

        ulong mt = GetObjectMethodTable();
        if (mt == 0) { Output?.WriteLine("No valid Object MT — skipping"); return; }

        HResult hr1 = dac15.GetMethodTableSlotEnumerator(mt, out IntPtr pEnum1);
        HResult hr2 = dac15.GetMethodTableSlotEnumerator(mt, out IntPtr pEnum2);

        Output?.WriteLine($"Enum1: hr={hr1}, ptr=0x{pEnum1:X}");
        Output?.WriteLine($"Enum2: hr={hr2}, ptr=0x{pEnum2:X}");

        if (!hr1.Succeeded || pEnum1 == IntPtr.Zero || !hr2.Succeeded || pEnum2 == IntPtr.Zero)
        {
            if (hr1.Succeeded && pEnum1 != IntPtr.Zero) SafeRelease(pEnum1);
            if (hr2.Succeeded && pEnum2 != IntPtr.Zero) SafeRelease(pEnum2);
            Output?.WriteLine("Could not create both enumerators — skipping");
            return;
        }

        try
        {
            EnumGetCount(pEnum1, out uint count1);
            EnumGetCount(pEnum2, out uint count2);
            Output?.WriteLine($"Count1={count1}, Count2={count2}");
            Assert.Equal(count1, count2);
        }
        finally
        {
            SafeRelease(pEnum1);
            SafeRelease(pEnum2);
        }
    }

    // ====================================================================
    // SOSMethodData field validation
    // ====================================================================

    [Fact]
    public void MethodData_FieldsAreReasonable()
    {
        if (SkipIfUnavailable()) return;
        using var dac15 = GetSosDac15();
        if (dac15 is null) { Output?.WriteLine("ISOSDacInterface15 not supported — skipping"); return; }

        ulong mt = GetObjectMethodTable();
        if (mt == 0) { Output?.WriteLine("No valid Object MT — skipping"); return; }

        HResult hr = dac15.GetMethodTableSlotEnumerator(mt, out IntPtr pEnum);
        if (!hr.Succeeded || pEnum == IntPtr.Zero)
        {
            Output?.WriteLine($"GetMethodTableSlotEnumerator failed: hr={hr}");
            return;
        }

        try
        {
            EnumGetCount(pEnum, out uint count);
            if (count == 0) { Output?.WriteLine("No methods — skipping"); return; }

            SOSMethodData[] buf = new SOSMethodData[count];
            EnumNext(pEnum, buf, out uint needed);

            for (int i = 0; i < (int)needed; i++)
            {
                var m = buf[i];
                // MethodDesc should be non-zero
                Assert.NotEqual(0UL, m.MethodDesc);
                // DefiningMethodTable should be non-zero (inherited methods have the parent MT)
                Assert.NotEqual(0UL, m.DefiningMethodTable);
                // DefiningModule should be non-zero
                Assert.NotEqual(0UL, m.DefiningModule);
                // Token should be a MethodDef token (0x06xxxxxx) or 0
                if (m.Token != 0)
                    Assert.Equal(0x06000000u, m.Token & 0xFF000000u);
                // Slot should be < some reasonable limit or 0xFFFFFFFF (EnC methods)
                Assert.True(m.Slot < 10000 || m.Slot == 0xFFFFFFFF,
                    $"Slot {m.Slot} seems unreasonably large");

                Output?.WriteLine($"  [{i}] MD=0x{m.MethodDesc:X} EP=0x{m.Entrypoint:X} DefMT=0x{m.DefiningMethodTable:X} Token=0x{m.Token:X8} Slot={m.Slot}");
            }
            Output?.WriteLine($"All {needed} methods have reasonable fields");
        }
        finally
        {
            SafeRelease(pEnum);
        }
    }

    // ====================================================================
    // Cross-interface: verify MethodDesc is valid via ISOSDacInterface
    // ====================================================================

    [Fact]
    public void CrossInterface_MethodDesc_IsValid()
    {
        if (SkipIfUnavailable()) return;
        using var dac15 = GetSosDac15();
        if (dac15 is null) { Output?.WriteLine("ISOSDacInterface15 not supported — skipping"); return; }

        ulong mt = GetObjectMethodTable();
        if (mt == 0) { Output?.WriteLine("No valid Object MT — skipping"); return; }

        HResult hr = dac15.GetMethodTableSlotEnumerator(mt, out IntPtr pEnum);
        if (!hr.Succeeded || pEnum == IntPtr.Zero)
        {
            Output?.WriteLine($"GetMethodTableSlotEnumerator failed: hr={hr}");
            return;
        }

        try
        {
            SOSMethodData[] buf = new SOSMethodData[1];
            EnumNext(pEnum, buf, out uint needed);
            if (needed == 0) { Output?.WriteLine("No methods — skipping"); return; }

            var m = buf[0];
            Output?.WriteLine($"First method: MD=0x{m.MethodDesc:X} Token=0x{m.Token:X8}");

            // Validate the MethodDesc via ISOSDacInterface::GetMethodDescData
            HResult hrMD = Fixture.SosDac.GetMethodDescData(m.MethodDesc, 0, out var mdData);
            Output?.WriteLine($"GetMethodDescData(0x{m.MethodDesc:X}): hr={hrMD}");

            if (hrMD.Succeeded)
            {
                // Token should match
                if (m.Token != 0)
                    Assert.Equal(m.Token, mdData.MDToken);
                Output?.WriteLine($"  Validated: MethodTable=0x{mdData.MethodTablePtr:X}, Token=0x{mdData.MDToken:X8}");
            }
        }
        finally
        {
            SafeRelease(pEnum);
        }
    }

    // ====================================================================
    // Walk multiple MTs
    // ====================================================================

    [Fact]
    public void GetMethodTableSlotEnumerator_MultipleMethodTables()
    {
        if (SkipIfUnavailable()) return;
        using var dac15 = GetSosDac15();
        if (dac15 is null) { Output?.WriteLine("ISOSDacInterface15 not supported — skipping"); return; }

        ulong module = GetFirstModule();
        if (module == 0) { Output?.WriteLine("No module found — skipping"); return; }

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

            HResult hrEnum = dac15.GetMethodTableSlotEnumerator(mt, out IntPtr pEnum);
            if (hrEnum.Succeeded && pEnum != IntPtr.Zero)
            {
                EnumGetCount(pEnum, out uint count);
                Output?.WriteLine($"MT[{mtCount}]=0x{mt:X}: {count} method slots");
                SafeRelease(pEnum);
            }
            else
            {
                Output?.WriteLine($"MT[{mtCount}]=0x{mt:X}: GetMethodTableSlotEnumerator hr={hrEnum}");
            }
        }

        Output?.WriteLine($"Tested {mtCount} MethodTables — no crashes");
        Assert.True(mtCount > 0, "Should have found at least one MethodTable to test");
    }

    // ====================================================================
    // Stress: rapid repeated calls
    // ====================================================================

    [Fact]
    public void GetMethodTableSlotEnumerator_RapidCalls_InvalidAddresses()
    {
        if (SkipIfUnavailable()) return;
        using var dac15 = GetSosDac15();
        if (dac15 is null) { Output?.WriteLine("ISOSDacInterface15 not supported — skipping"); return; }

        int successCount = 0, failCount = 0;
        for (int i = 0; i < 50; i++)
        {
            ulong addr = (ulong)(i * 0x1000);
            HResult hr = dac15.GetMethodTableSlotEnumerator(addr, out IntPtr pEnum);
            if (hr.Succeeded && pEnum != IntPtr.Zero)
            {
                successCount++;
                SafeRelease(pEnum);
            }
            else
            {
                failCount++;
            }
        }
        Output?.WriteLine($"Rapid calls (50 iterations): {successCount} success, {failCount} fail — no crashes");
    }

    [Fact]
    public void GetMethodTableSlotEnumerator_RapidCalls_ValidMT()
    {
        if (SkipIfUnavailable()) return;
        using var dac15 = GetSosDac15();
        if (dac15 is null) { Output?.WriteLine("ISOSDacInterface15 not supported — skipping"); return; }

        ulong mt = GetObjectMethodTable();
        if (mt == 0) { Output?.WriteLine("No valid Object MT — skipping"); return; }

        for (int i = 0; i < 20; i++)
        {
            HResult hr = dac15.GetMethodTableSlotEnumerator(mt, out IntPtr pEnum);
            Assert.True(hr.Succeeded, $"Iteration {i}: hr={hr}");
            Assert.NotEqual(IntPtr.Zero, pEnum);
            SafeRelease(pEnum);
        }
        Output?.WriteLine("20 rapid enumerator creations on Object MT — no crashes, all succeeded");
    }

    // ====================================================================
    // Consistency: same MT returns same count
    // ====================================================================

    [Fact]
    public void GetMethodTableSlotEnumerator_Consistency()
    {
        if (SkipIfUnavailable()) return;
        using var dac15 = GetSosDac15();
        if (dac15 is null) { Output?.WriteLine("ISOSDacInterface15 not supported — skipping"); return; }

        ulong mt = GetObjectMethodTable();
        if (mt == 0) { Output?.WriteLine("No valid Object MT — skipping"); return; }

        HResult hr1 = dac15.GetMethodTableSlotEnumerator(mt, out IntPtr pEnum1);
        HResult hr2 = dac15.GetMethodTableSlotEnumerator(mt, out IntPtr pEnum2);

        Assert.Equal(hr1.Value, hr2.Value);

        if (hr1.Succeeded && pEnum1 != IntPtr.Zero && hr2.Succeeded && pEnum2 != IntPtr.Zero)
        {
            EnumGetCount(pEnum1, out uint count1);
            EnumGetCount(pEnum2, out uint count2);
            Assert.Equal(count1, count2);
            Output?.WriteLine($"Both enumerators report {count1} methods — consistent");
            SafeRelease(pEnum1);
            SafeRelease(pEnum2);
        }
        else
        {
            if (hr1.Succeeded && pEnum1 != IntPtr.Zero) SafeRelease(pEnum1);
            if (hr2.Succeeded && pEnum2 != IntPtr.Zero) SafeRelease(pEnum2);
        }
    }

    // ====================================================================
    // String MT: enumerate all and verify richer data
    // ====================================================================

    [Fact]
    public void EnumerateMethodSlots_StringMT()
    {
        if (SkipIfUnavailable()) return;
        using var dac15 = GetSosDac15();
        if (dac15 is null) { Output?.WriteLine("ISOSDacInterface15 not supported — skipping"); return; }

        ulong mt = GetStringMethodTable();
        if (mt == 0) { Output?.WriteLine("No valid String MT — skipping"); return; }

        HResult hr = dac15.GetMethodTableSlotEnumerator(mt, out IntPtr pEnum);
        if (!hr.Succeeded || pEnum == IntPtr.Zero)
        {
            Output?.WriteLine($"GetMethodTableSlotEnumerator(String) failed: hr={hr}");
            return;
        }

        try
        {
            EnumGetCount(pEnum, out uint count);
            Output?.WriteLine($"String MT=0x{mt:X}: {count} method slots");

            // String has many more methods than Object, enumerate in batch
            SOSMethodData[] buf = new SOSMethodData[Math.Max(count, 1)];
            EnumNext(pEnum, buf, out uint needed);
            Output?.WriteLine($"Enumerated {needed} methods");

            int withEntrypoint = 0;
            int inheritedFromOther = 0;
            for (int i = 0; i < (int)needed; i++)
            {
                if (buf[i].Entrypoint != 0) withEntrypoint++;
                if (buf[i].DefiningMethodTable != mt) inheritedFromOther++;
            }
            Output?.WriteLine($"  {withEntrypoint} with entrypoints, {inheritedFromOther} inherited from other MTs");
        }
        finally
        {
            SafeRelease(pEnum);
        }
    }
}
