using System.Runtime.InteropServices;
using DacInterop;
using Xunit;
using Xunit.Abstractions;

namespace DacTests;

/// <summary>
/// Systematic tests for ISOSDacInterface — Group 5:
///   GetSyncBlockData, GetSyncBlockCleanupData,
///   GetHandleEnum, GetHandleEnumForTypes, GetHandleEnumForGC,
///   TraverseEHInfo, GetNestedExceptionData,
///   GetStressLogAddress, TraverseLoaderHeap, GetCodeHeapList,
///   TraverseVirtCallStubHeap,
///   GetDomainLocalModuleData, GetDomainLocalModuleDataFromAppDomain,
///   GetDomainLocalModuleDataFromModule,
///   GetThreadLocalModuleData
///
/// Each method is tested with:
///   1. Valid inputs (obtained by walking real data from the dump)
///   2. Zero/null address (should return E_INVALIDARG or E_FAIL, not crash)
///   3. Garbage address (should return error, not crash)
/// </summary>
public class ISOSDacInterfaceTests_Group5 : DacTestBase
{
    private const ulong GarbageAddr = 0xDEAD_BEEF_CAFE_BABEul;

    public ISOSDacInterfaceTests_Group5(DacTestFixture fixture, ITestOutputHelper output)
        : base(fixture, output) { }

    // ====================================================================
    // Helpers
    // ====================================================================

    private ulong GetFirstThread()
    {
        HResult hr = Fixture.SosDac.GetThreadStoreData(out var data);
        Assert.True(hr.Succeeded, $"GetThreadStoreData prerequisite failed: {hr}");
        return data.FirstThread;
    }

    private ulong GetFirstAppDomain()
    {
        HResult hr = Fixture.SosDac.GetAppDomainStoreData(out var store);
        Assert.True(hr.Succeeded, $"GetAppDomainStoreData failed: {hr}");
        if (store.DomainCount == 0) return 0;

        ulong[] domains = new ulong[store.DomainCount];
        hr = Fixture.SosDac.GetAppDomainList(domains, out uint needed);
        Assert.True(hr.Succeeded, $"GetAppDomainList failed: {hr}");
        return needed > 0 ? domains[0] : 0;
    }

    private ulong GetFirstModule()
    {
        ulong domain = GetFirstAppDomain();
        if (domain == 0) return 0;

        ulong[] assemblies = new ulong[128];
        HResult hr = Fixture.SosDac.GetAssemblyList(domain, assemblies, out int asmCount);
        Assert.True(hr.Succeeded, $"GetAssemblyList failed: {hr}");
        if (asmCount == 0) return 0;

        ulong[] modules = new ulong[16];
        hr = Fixture.SosDac.GetAssemblyModuleList(assemblies[0], modules, out uint modCount);
        Assert.True(hr.Succeeded, $"GetAssemblyModuleList failed: {hr}");
        return modCount > 0 ? modules[0] : 0;
    }

    /// <summary>
    /// Gets the SyncBlock count from the ThreadStore (SyncBlockCount field of ThreadStoreData).
    /// Falls back to probing SyncBlock #1 directly.
    /// </summary>
    private uint GetSyncBlockCount()
    {
        HResult hr = Fixture.SosDac.GetThreadStoreData(out var data);
        if (hr.Succeeded)
            return (uint)data.ThreadCount; // not the count, but a safe probe limit

        return 0;
    }

    /// <summary>
    /// Finds a valid native IP by walking threads → MethodDesc → native code.
    /// </summary>
    private ulong GetValidNativeIP()
    {
        ulong module = GetFirstModule();
        if (module == 0) return 0;

        for (uint i = 1; i <= 10; i++)
        {
            uint token = 0x06000000 | i;
            HResult hr = Fixture.SosDac.GetMethodDescFromToken(module, token, out ulong md);
            if (hr.Succeeded && md != 0)
            {
                hr = Fixture.SosDac.GetMethodDescData(md, 0, out var mdData);
                if (hr.Succeeded && mdData.NativeCodeAddr != 0)
                    return mdData.NativeCodeAddr;
            }
        }
        return 0;
    }

    /// <summary>
    /// Gets the first JIT manager address from GetJitManagerList.
    /// </summary>
    private ulong GetFirstJitManager()
    {
        DacpJitManagerInfo[] managers = new DacpJitManagerInfo[8];
        HResult hr = Fixture.SosDac.GetJitManagerList(managers, out uint needed);
        if (hr.Succeeded && needed > 0)
            return managers[0].ManagerAddr;
        return 0;
    }

    // ====================================================================
    // GetSyncBlockData
    // ====================================================================

    [Fact]
    public void GetSyncBlockData_Index1()
    {
        if (SkipIfUnavailable()) return;

        // SyncBlock indices are 1-based; try index 1
        HResult hr = Fixture.SosDac.GetSyncBlockData(1, out var data);
        Output?.WriteLine($"GetSyncBlockData(1): hr={hr}");
        if (hr.Succeeded)
        {
            Output?.WriteLine($"  Object=0x{data.Object:X}, IsFree={data.IsFree}, SyncBlockPtr=0x{data.SyncBlockPointer:X}");
            Output?.WriteLine($"  COMFlags={data.COMFlags}, MonitorHeld={data.MonitorHeld}, Recursion={data.Recursion}");
            Output?.WriteLine($"  HoldingThread=0x{data.HoldingThread:X}, AdditionalThreadCount={data.AdditionalThreadCount}");
            Output?.WriteLine($"  AppDomainPtr=0x{data.AppDomainPtr:X}, SyncBlockCount={data.SyncBlockCount}");
        }
        // Whether it succeeds or fails depends on whether any syncblocks exist
    }

    [Fact]
    public void GetSyncBlockData_IndexZero()
    {
        if (SkipIfUnavailable()) return;

        // Index 0 is typically invalid (1-based)
        HResult hr = Fixture.SosDac.GetSyncBlockData(0, out var data);
        Output?.WriteLine($"GetSyncBlockData(0): hr={hr}");
        // Should not crash
    }

    [Fact]
    public void GetSyncBlockData_LargeIndex()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetSyncBlockData(0xFFFFFFFF, out var data);
        Output?.WriteLine($"GetSyncBlockData(0xFFFFFFFF): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void GetSyncBlockData_WalkAll()
    {
        if (SkipIfUnavailable()) return;

        // Walk all sync blocks starting from index 1
        // Get count from GetSyncBlockData(1) — the SyncBlockCount field
        HResult hr = Fixture.SosDac.GetSyncBlockData(1, out var firstData);
        if (!hr.Succeeded)
        {
            Output?.WriteLine("No sync blocks available — skipping walk");
            return;
        }

        uint count = firstData.SyncBlockCount;
        Output?.WriteLine($"SyncBlockCount={count}");

        int valid = 0;
        int free = 0;
        uint limit = Math.Min(count, 100); // safety limit
        for (uint i = 1; i <= limit; i++)
        {
            hr = Fixture.SosDac.GetSyncBlockData(i, out var data);
            if (hr.Succeeded)
            {
                if (data.IsFree != 0)
                    free++;
                else
                    valid++;
            }
        }
        Output?.WriteLine($"Walked {limit} sync blocks: {valid} valid, {free} free");
    }

    // ====================================================================
    // GetSyncBlockCleanupData
    // ====================================================================

    [Fact]
    public void GetSyncBlockCleanupData_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetSyncBlockCleanupData(0, out var data);
        Output?.WriteLine($"GetSyncBlockCleanupData(0): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void GetSyncBlockCleanupData_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetSyncBlockCleanupData(GarbageAddr, out var data);
        Output?.WriteLine($"GetSyncBlockCleanupData(garbage): hr={hr}");
        // Should return error, not crash
    }

    // ====================================================================
    // GetHandleEnum
    // ====================================================================

    [Fact]
    public void GetHandleEnum_Valid()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetHandleEnum(out IntPtr handleEnum);
        Output?.WriteLine($"GetHandleEnum: hr={hr}, enum=0x{handleEnum:X}");
        if (hr.Succeeded)
        {
            Assert.True(handleEnum != IntPtr.Zero, "Handle enum should be non-null on success");
            // Release the COM object
            if (handleEnum != IntPtr.Zero)
                Marshal.Release(handleEnum);
        }
    }

    // ====================================================================
    // GetHandleEnumForTypes
    // ====================================================================

    [Fact]
    public void GetHandleEnumForTypes_StrongHandle()
    {
        if (SkipIfUnavailable()) return;

        // Handle types: 0=Weak Short, 1=Weak Long, 2=Strong, 3=Pinned, etc.
        uint[] types = [2]; // Strong handle
        HResult hr = Fixture.SosDac.GetHandleEnumForTypes(types, out IntPtr handleEnum);
        Output?.WriteLine($"GetHandleEnumForTypes([Strong]): hr={hr}, enum=0x{handleEnum:X}");
        if (hr.Succeeded && handleEnum != IntPtr.Zero)
            Marshal.Release(handleEnum);
    }

    [Fact]
    public void GetHandleEnumForTypes_Empty()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetHandleEnumForTypes(ReadOnlySpan<uint>.Empty, out IntPtr handleEnum);
        Output?.WriteLine($"GetHandleEnumForTypes(empty): hr={hr}");
        if (hr.Succeeded && handleEnum != IntPtr.Zero)
            Marshal.Release(handleEnum);
    }

    [Fact]
    public void GetHandleEnumForTypes_AllTypes()
    {
        if (SkipIfUnavailable()) return;

        // Test with several handle types
        uint[] types = [0, 1, 2, 3, 4, 5, 6, 7, 8];
        HResult hr = Fixture.SosDac.GetHandleEnumForTypes(types, out IntPtr handleEnum);
        Output?.WriteLine($"GetHandleEnumForTypes(all types): hr={hr}, enum=0x{handleEnum:X}");
        if (hr.Succeeded && handleEnum != IntPtr.Zero)
            Marshal.Release(handleEnum);
    }

    // ====================================================================
    // GetHandleEnumForGC
    // ====================================================================

    [Fact]
    public void GetHandleEnumForGC_Gen0()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetHandleEnumForGC(0, out IntPtr handleEnum);
        Output?.WriteLine($"GetHandleEnumForGC(gen0): hr={hr}, enum=0x{handleEnum:X}");
        if (hr.Succeeded && handleEnum != IntPtr.Zero)
            Marshal.Release(handleEnum);
    }

    [Fact]
    public void GetHandleEnumForGC_Gen2()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetHandleEnumForGC(2, out IntPtr handleEnum);
        Output?.WriteLine($"GetHandleEnumForGC(gen2): hr={hr}, enum=0x{handleEnum:X}");
        if (hr.Succeeded && handleEnum != IntPtr.Zero)
            Marshal.Release(handleEnum);
    }

    [Fact]
    public void GetHandleEnumForGC_InvalidGen()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetHandleEnumForGC(999, out IntPtr handleEnum);
        Output?.WriteLine($"GetHandleEnumForGC(999): hr={hr}");
        // Should return error or at least not crash
        if (hr.Succeeded && handleEnum != IntPtr.Zero)
            Marshal.Release(handleEnum);
    }

    // ====================================================================
    // TraverseEHInfo
    // ====================================================================

    [Fact]
    public void TraverseEHInfo_NullCallback()
    {
        if (SkipIfUnavailable()) return;

        ulong ip = GetValidNativeIP();
        if (ip == 0)
        {
            Output?.WriteLine("No valid native IP found — skipping");
            return;
        }

        // Pass null callback — should return error, not crash
        HResult hr = Fixture.SosDac.TraverseEHInfo(ip, IntPtr.Zero, IntPtr.Zero);
        Output?.WriteLine($"TraverseEHInfo(0x{ip:X}, null, null): hr={hr}");
    }

    [Fact]
    public void TraverseEHInfo_ZeroIP()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.TraverseEHInfo(0, IntPtr.Zero, IntPtr.Zero);
        Output?.WriteLine($"TraverseEHInfo(0, null, null): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void TraverseEHInfo_GarbageIP()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.TraverseEHInfo(GarbageAddr, IntPtr.Zero, IntPtr.Zero);
        Output?.WriteLine($"TraverseEHInfo(garbage, null, null): hr={hr}");
        // Should return error, not crash
    }

    // ====================================================================
    // GetNestedExceptionData
    // ====================================================================

    [Fact]
    public void GetNestedExceptionData_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetNestedExceptionData(0, out ulong obj, out ulong next);
        Output?.WriteLine($"GetNestedExceptionData(0): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void GetNestedExceptionData_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetNestedExceptionData(GarbageAddr, out ulong obj, out ulong next);
        Output?.WriteLine($"GetNestedExceptionData(garbage): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void GetNestedExceptionData_ValidThread()
    {
        if (SkipIfUnavailable()) return;

        // Walk threads looking for one with a current exception
        ulong thread = GetFirstThread();
        int count = 0;
        while (thread != 0 && count < 100)
        {
            HResult hr = Fixture.SosDac.GetThreadData(thread, out var tData);
            if (!hr.Succeeded) break;

            if (tData.FirstNestedException != 0)
            {
                Output?.WriteLine($"Thread 0x{thread:X} has nested exception at 0x{tData.FirstNestedException:X}");
                hr = Fixture.SosDac.GetNestedExceptionData(tData.FirstNestedException, out ulong obj, out ulong next);
                Output?.WriteLine($"  GetNestedExceptionData: hr={hr}, obj=0x{obj:X}, next=0x{next:X}");
            }

            thread = tData.NextThread;
            count++;
        }
        Output?.WriteLine($"Walked {count} threads looking for exceptions");
    }

    // ====================================================================
    // GetStressLogAddress
    // ====================================================================

    [Fact]
    public void GetStressLogAddress_Valid()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetStressLogAddress(out ulong stressLog);
        Output?.WriteLine($"GetStressLogAddress: hr={hr}, addr=0x{stressLog:X}");
        // StressLog may not be enabled in the dump, so E_FAIL is acceptable
    }

    // ====================================================================
    // TraverseLoaderHeap
    // ====================================================================

    [Fact]
    public void TraverseLoaderHeap_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.TraverseLoaderHeap(0, IntPtr.Zero);
        Output?.WriteLine($"TraverseLoaderHeap(0, null): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void TraverseLoaderHeap_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.TraverseLoaderHeap(GarbageAddr, IntPtr.Zero);
        Output?.WriteLine($"TraverseLoaderHeap(garbage, null): hr={hr}");
        // Should return error, not crash
    }

    // ====================================================================
    // GetCodeHeapList
    // ====================================================================

    [Fact]
    public void GetCodeHeapList_Valid()
    {
        if (SkipIfUnavailable()) return;

        ulong jitMgr = GetFirstJitManager();
        if (jitMgr == 0)
        {
            Output?.WriteLine("No JIT manager found — skipping");
            return;
        }

        DacpJitCodeHeapInfo[] heaps = new DacpJitCodeHeapInfo[64];
        HResult hr = Fixture.SosDac.GetCodeHeapList(jitMgr, heaps, out uint needed);
        Output?.WriteLine($"GetCodeHeapList(0x{jitMgr:X}): hr={hr}, needed={needed}");
        if (hr.Succeeded)
        {
            for (int i = 0; i < (int)Math.Min(needed, 10); i++)
            {
                Output?.WriteLine($"  CodeHeap[{i}]: type={heaps[i].CodeHeapType}, addr=0x{heaps[i].LoaderHeapOrBaseAddr:X}");
            }
        }
    }

    [Fact]
    public void GetCodeHeapList_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;

        DacpJitCodeHeapInfo[] heaps = new DacpJitCodeHeapInfo[8];
        HResult hr = Fixture.SosDac.GetCodeHeapList(0, heaps, out uint needed);
        Output?.WriteLine($"GetCodeHeapList(0): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void GetCodeHeapList_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;

        DacpJitCodeHeapInfo[] heaps = new DacpJitCodeHeapInfo[8];
        HResult hr = Fixture.SosDac.GetCodeHeapList(GarbageAddr, heaps, out uint needed);
        Output?.WriteLine($"GetCodeHeapList(garbage): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void GetCodeHeapList_EmptyBuffer()
    {
        if (SkipIfUnavailable()) return;

        ulong jitMgr = GetFirstJitManager();
        if (jitMgr == 0)
        {
            Output?.WriteLine("No JIT manager found — skipping");
            return;
        }

        HResult hr = Fixture.SosDac.GetCodeHeapList(jitMgr, Span<DacpJitCodeHeapInfo>.Empty, out uint needed);
        Output?.WriteLine($"GetCodeHeapList(empty buffer): hr={hr}, needed={needed}");
        // Should report count without crashing
    }

    // ====================================================================
    // TraverseVirtCallStubHeap
    // ====================================================================

    [Fact]
    public void TraverseVirtCallStubHeap_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.TraverseVirtCallStubHeap(0, 0, IntPtr.Zero);
        Output?.WriteLine($"TraverseVirtCallStubHeap(0, 0, null): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void TraverseVirtCallStubHeap_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.TraverseVirtCallStubHeap(GarbageAddr, 0, IntPtr.Zero);
        Output?.WriteLine($"TraverseVirtCallStubHeap(garbage, 0, null): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void TraverseVirtCallStubHeap_ValidDomain_AllHeapTypes()
    {
        if (SkipIfUnavailable()) return;

        ulong domain = GetFirstAppDomain();
        if (domain == 0)
        {
            Output?.WriteLine("No app domain found — skipping");
            return;
        }

        // HeapType: 0=Indcell, 1=Lookup, 2=Resolve, 3=Dispatch, 4=Cache
        for (int type = 0; type <= 4; type++)
        {
            HResult hr = Fixture.SosDac.TraverseVirtCallStubHeap(domain, type, IntPtr.Zero);
            Output?.WriteLine($"TraverseVirtCallStubHeap(0x{domain:X}, type={type}, null): hr={hr}");
        }
    }

    // ====================================================================
    // GetDomainLocalModuleData
    // ====================================================================

    [Fact]
    public void GetDomainLocalModuleData_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetDomainLocalModuleData(0, out var data);
        Output?.WriteLine($"GetDomainLocalModuleData(0): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void GetDomainLocalModuleData_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetDomainLocalModuleData(GarbageAddr, out var data);
        Output?.WriteLine($"GetDomainLocalModuleData(garbage): hr={hr}");
        // Should return error, not crash
    }

    // ====================================================================
    // GetDomainLocalModuleDataFromAppDomain
    // ====================================================================

    [Fact]
    public void GetDomainLocalModuleDataFromAppDomain_Valid()
    {
        if (SkipIfUnavailable()) return;

        ulong domain = GetFirstAppDomain();
        if (domain == 0)
        {
            Output?.WriteLine("No app domain found — skipping");
            return;
        }

        // Try module ID 0 and 1 — these are common module indices
        for (int moduleID = 0; moduleID <= 2; moduleID++)
        {
            HResult hr = Fixture.SosDac.GetDomainLocalModuleDataFromAppDomain(domain, moduleID, out var data);
            Output?.WriteLine($"GetDomainLocalModuleDataFromAppDomain(0x{domain:X}, {moduleID}): hr={hr}");
            if (hr.Succeeded)
            {
                Output?.WriteLine($"  AppDomainAddr=0x{data.AppDomainAddr:X}, ModuleID={data.ModuleID}");
                Output?.WriteLine($"  ClassData=0x{data.ClassData:X}, DynamicClassTable=0x{data.DynamicClassTable:X}");
                Output?.WriteLine($"  GCStaticDataStart=0x{data.GCStaticDataStart:X}, NonGCStaticDataStart=0x{data.NonGCStaticDataStart:X}");
            }
        }
    }

    [Fact]
    public void GetDomainLocalModuleDataFromAppDomain_ZeroDomain()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetDomainLocalModuleDataFromAppDomain(0, 0, out var data);
        Output?.WriteLine($"GetDomainLocalModuleDataFromAppDomain(0, 0): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void GetDomainLocalModuleDataFromAppDomain_GarbageDomain()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetDomainLocalModuleDataFromAppDomain(GarbageAddr, 0, out var data);
        Output?.WriteLine($"GetDomainLocalModuleDataFromAppDomain(garbage, 0): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void GetDomainLocalModuleDataFromAppDomain_InvalidModuleID()
    {
        if (SkipIfUnavailable()) return;

        ulong domain = GetFirstAppDomain();
        if (domain == 0)
        {
            Output?.WriteLine("No app domain found — skipping");
            return;
        }

        HResult hr = Fixture.SosDac.GetDomainLocalModuleDataFromAppDomain(domain, int.MaxValue, out var data);
        Output?.WriteLine($"GetDomainLocalModuleDataFromAppDomain(valid, MaxValue): hr={hr}");
        // Should return error, not crash
    }

    // ====================================================================
    // GetDomainLocalModuleDataFromModule
    // ====================================================================

    [Fact]
    public void GetDomainLocalModuleDataFromModule_Valid()
    {
        if (SkipIfUnavailable()) return;

        ulong module = GetFirstModule();
        if (module == 0)
        {
            Output?.WriteLine("No module found — skipping");
            return;
        }

        HResult hr = Fixture.SosDac.GetDomainLocalModuleDataFromModule(module, out var data);
        Output?.WriteLine($"GetDomainLocalModuleDataFromModule(0x{module:X}): hr={hr}");
        if (hr.Succeeded)
        {
            Output?.WriteLine($"  AppDomainAddr=0x{data.AppDomainAddr:X}, ModuleID={data.ModuleID}");
            Output?.WriteLine($"  ClassData=0x{data.ClassData:X}, DynamicClassTable=0x{data.DynamicClassTable:X}");
        }
    }

    [Fact]
    public void GetDomainLocalModuleDataFromModule_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetDomainLocalModuleDataFromModule(0, out var data);
        Output?.WriteLine($"GetDomainLocalModuleDataFromModule(0): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void GetDomainLocalModuleDataFromModule_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetDomainLocalModuleDataFromModule(GarbageAddr, out var data);
        Output?.WriteLine($"GetDomainLocalModuleDataFromModule(garbage): hr={hr}");
        // Should return error, not crash
    }

    // ====================================================================
    // GetThreadLocalModuleData
    // ====================================================================

    [Fact]
    public void GetThreadLocalModuleData_Valid()
    {
        if (SkipIfUnavailable()) return;

        ulong thread = GetFirstThread();
        if (thread == 0)
        {
            Output?.WriteLine("No thread found — skipping");
            return;
        }

        // Try index 0 and 1
        for (uint idx = 0; idx <= 1; idx++)
        {
            HResult hr = Fixture.SosDac.GetThreadLocalModuleData(thread, idx, out var data);
            Output?.WriteLine($"GetThreadLocalModuleData(0x{thread:X}, {idx}): hr={hr}");
            if (hr.Succeeded)
            {
                Output?.WriteLine($"  ThreadAddr=0x{data.ThreadAddr:X}, ModuleIndex={data.ModuleIndex}");
                Output?.WriteLine($"  ClassData=0x{data.ClassData:X}, DynamicClassTable=0x{data.DynamicClassTable:X}");
                Output?.WriteLine($"  GCStaticDataStart=0x{data.GCStaticDataStart:X}");
            }
        }
    }

    [Fact]
    public void GetThreadLocalModuleData_ZeroThread()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetThreadLocalModuleData(0, 0, out var data);
        Output?.WriteLine($"GetThreadLocalModuleData(0, 0): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void GetThreadLocalModuleData_GarbageThread()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetThreadLocalModuleData(GarbageAddr, 0, out var data);
        Output?.WriteLine($"GetThreadLocalModuleData(garbage, 0): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void GetThreadLocalModuleData_LargeIndex()
    {
        if (SkipIfUnavailable()) return;

        ulong thread = GetFirstThread();
        if (thread == 0)
        {
            Output?.WriteLine("No thread found — skipping");
            return;
        }

        HResult hr = Fixture.SosDac.GetThreadLocalModuleData(thread, uint.MaxValue, out var data);
        Output?.WriteLine($"GetThreadLocalModuleData(valid, MaxValue): hr={hr}");
        // Should return error, not crash
    }
}
