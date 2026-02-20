using System.Runtime.InteropServices;
using DacInterop;
using Xunit;
using Xunit.Abstractions;

namespace DacTests;

/// <summary>
/// Systematic tests for ISOSDacInterface — Group 2:
///   GetThread*, GetMethodDesc*, GetCodeHeaderData, GetJitManager*,
///   GetThreadpoolData, GetWorkRequestData, GetHillClimbingLogEntry
///
/// Each method is tested with:
///   1. Valid inputs (obtained by walking real data from the dump)
///   2. Zero/null address (should return E_INVALIDARG or E_FAIL, not crash)
///   3. Garbage address (should return error, not crash)
/// </summary>
public class ISOSDacInterfaceTests_Group2 : DacTestBase
{
    private const ulong GarbageAddr = 0xDEAD_BEEF_CAFE_BABEul;

    public ISOSDacInterfaceTests_Group2(DacTestFixture fixture, ITestOutputHelper output)
        : base(fixture, output) { }

    // ====================================================================
    // Helpers: retrieve valid addresses from the dump
    // ====================================================================

    private ulong GetFirstThread()
    {
        HResult hr = Fixture.SosDac.GetThreadStoreData(out var data);
        Assert.True(hr.Succeeded, $"GetThreadStoreData prerequisite failed: {hr}");
        return data.FirstThread;
    }

    private ulong GetFirstModule()
    {
        // Walk: AppDomainStore → first domain → first assembly → first module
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

    /// <summary>
    /// Finds a valid MethodDesc by getting a module, then probing token 0x06000001
    /// (first method in the module's metadata).
    /// </summary>
    private ulong GetFirstMethodDesc()
    {
        ulong module = GetFirstModule();
        if (module == 0) return 0;

        // Try the first few method tokens (0x06000001..0x0600000A)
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
    /// Finds a valid native IP by getting a MethodDesc with native code.
    /// </summary>
    private ulong GetJittedIP()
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
                return data.NativeCodeAddr;
        }
        return 0;
    }

    // ====================================================================
    // GetThreadData
    // ====================================================================

    [Fact]
    public void GetThreadData_Valid()
    {
        if (SkipIfUnavailable()) return;
        ulong thread = GetFirstThread();
        if (thread == 0) { Output?.WriteLine("No thread found."); return; }

        HResult hr = Fixture.SosDac.GetThreadData(thread, out var data);
        Assert.True(hr.Succeeded, $"GetThreadData(0x{thread:X}) failed: {hr}");
        Assert.True(data.OsThreadId != 0, "OsThreadId should not be zero");
        Output?.WriteLine($"Thread 0x{thread:X}: osId={data.OsThreadId}, state=0x{data.State:X}, domain=0x{data.Domain:X}");
    }

    [Fact]
    public void GetThreadData_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetThreadData(0, out _);
        Assert.False(hr.Succeeded, "GetThreadData(0) should fail");
        Output?.WriteLine($"GetThreadData(0): hr={hr}");
    }

    [Fact]
    public void GetThreadData_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetThreadData(GarbageAddr, out _);
        Assert.False(hr.Succeeded, "GetThreadData(garbage) should fail");
        Output?.WriteLine($"GetThreadData(garbage): hr={hr}");
    }

    [Fact]
    public void GetThreadData_WalkAllThreads()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetThreadStoreData(out var store);
        Assert.True(hr.Succeeded, $"GetThreadStoreData failed: {hr}");

        ulong current = store.FirstThread;
        int count = 0;
        while (current != 0 && count < store.ThreadCount + 10) // safety limit
        {
            hr = Fixture.SosDac.GetThreadData(current, out var data);
            Assert.True(hr.Succeeded, $"GetThreadData(0x{current:X}) failed on thread {count}: {hr}");
            Output?.WriteLine($"  Thread[{count}] 0x{current:X}: osId={data.OsThreadId}, state=0x{data.State:X}");
            current = data.NextThread;
            count++;
        }
        Output?.WriteLine($"Walked {count} threads (expected {store.ThreadCount})");
        Assert.Equal(store.ThreadCount, count);
    }

    // ====================================================================
    // GetThreadFromThinlockID
    // ====================================================================

    [Fact]
    public void GetThreadFromThinlockID_ZeroId()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetThreadFromThinlockID(0, out ulong thread);
        // May or may not succeed — should not crash
        Output?.WriteLine($"GetThreadFromThinlockID(0): hr={hr}, thread=0x{thread:X}");
    }

    [Fact]
    public void GetThreadFromThinlockID_LargeId()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetThreadFromThinlockID(0xFFFFFFFF, out ulong thread);
        Output?.WriteLine($"GetThreadFromThinlockID(0xFFFFFFFF): hr={hr}, thread=0x{thread:X}");
    }

    // ====================================================================
    // GetStackLimits
    // ====================================================================

    [Fact]
    public void GetStackLimits_Valid()
    {
        if (SkipIfUnavailable()) return;
        ulong thread = GetFirstThread();
        if (thread == 0) { Output?.WriteLine("No thread found."); return; }

        HResult hr = Fixture.SosDac.GetStackLimits(thread, out ulong lower, out ulong upper, out ulong fp);
        // May not be implemented in all runtimes — should not crash
        Output?.WriteLine($"GetStackLimits(0x{thread:X}): hr={hr}, lower=0x{lower:X}, upper=0x{upper:X}, fp=0x{fp:X}");
    }

    [Fact]
    public void GetStackLimits_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetStackLimits(0, out _, out _, out _);
        Output?.WriteLine($"GetStackLimits(0): hr={hr}");
    }

    [Fact]
    public void GetStackLimits_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetStackLimits(GarbageAddr, out _, out _, out _);
        Output?.WriteLine($"GetStackLimits(garbage): hr={hr}");
    }

    // ====================================================================
    // GetMethodDescData
    // ====================================================================

    [Fact]
    public void GetMethodDescData_Valid()
    {
        if (SkipIfUnavailable()) return;
        ulong md = GetFirstMethodDesc();
        if (md == 0) { Output?.WriteLine("No MethodDesc found."); return; }

        HResult hr = Fixture.SosDac.GetMethodDescData(md, 0, out var data);
        Assert.True(hr.Succeeded, $"GetMethodDescData(0x{md:X}) failed: {hr}");
        Assert.True(data.MethodTablePtr != 0, "MethodTablePtr should not be null");
        Output?.WriteLine($"MethodDesc 0x{md:X}: mt=0x{data.MethodTablePtr:X}, token=0x{data.MDToken:X}, hasNative={data.HasNativeCode}");
    }

    [Fact]
    public void GetMethodDescData_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetMethodDescData(0, 0, out _);
        Assert.False(hr.Succeeded, "GetMethodDescData(0) should fail");
        Output?.WriteLine($"GetMethodDescData(0): hr={hr}");
    }

    [Fact]
    public void GetMethodDescData_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetMethodDescData(GarbageAddr, 0, out _);
        Assert.False(hr.Succeeded, "GetMethodDescData(garbage) should fail");
        Output?.WriteLine($"GetMethodDescData(garbage): hr={hr}");
    }

    [Fact]
    public void GetMethodDescData_WithRejitData()
    {
        if (SkipIfUnavailable()) return;
        ulong md = GetFirstMethodDesc();
        if (md == 0) { Output?.WriteLine("No MethodDesc found."); return; }

        DacpReJitData[] rejitData = new DacpReJitData[4];
        HResult hr = Fixture.SosDac.GetMethodDescData(md, 0, out var data, rejitData, out uint rejitNeeded);
        Assert.True(hr.Succeeded, $"GetMethodDescData+rejit(0x{md:X}) failed: {hr}");
        Output?.WriteLine($"MethodDesc 0x{md:X}: rejitVersions={data.JittedRejitVersions}, rejitNeeded={rejitNeeded}");
    }

    // ====================================================================
    // GetMethodDescPtrFromIP
    // ====================================================================

    [Fact]
    public void GetMethodDescPtrFromIP_Valid()
    {
        if (SkipIfUnavailable()) return;
        ulong ip = GetJittedIP();
        if (ip == 0) { Output?.WriteLine("No jitted IP found."); return; }

        HResult hr = Fixture.SosDac.GetMethodDescPtrFromIP(ip, out ulong md);
        Assert.True(hr.Succeeded, $"GetMethodDescPtrFromIP(0x{ip:X}) failed: {hr}");
        Assert.True(md != 0, "MethodDesc should not be null for jitted IP");
        Output?.WriteLine($"IP 0x{ip:X} → MethodDesc 0x{md:X}");
    }

    [Fact]
    public void GetMethodDescPtrFromIP_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetMethodDescPtrFromIP(0, out ulong md);
        // Should return E_FAIL or similar, not crash
        Output?.WriteLine($"GetMethodDescPtrFromIP(0): hr={hr}, md=0x{md:X}");
    }

    [Fact]
    public void GetMethodDescPtrFromIP_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetMethodDescPtrFromIP(GarbageAddr, out ulong md);
        Output?.WriteLine($"GetMethodDescPtrFromIP(garbage): hr={hr}, md=0x{md:X}");
    }

    // ====================================================================
    // GetMethodDescName
    // ====================================================================

    [Fact]
    public void GetMethodDescName_Valid()
    {
        if (SkipIfUnavailable()) return;
        ulong md = GetFirstMethodDesc();
        if (md == 0) { Output?.WriteLine("No MethodDesc found."); return; }

        char[] buf = new char[512];
        HResult hr = Fixture.SosDac.GetMethodDescName(md, buf, out uint needed);
        Assert.True(hr.Succeeded, $"GetMethodDescName(0x{md:X}) failed: {hr}");
        string name = needed > 0 ? new string(buf, 0, (int)Math.Min(needed - 1, buf.Length)) : "<empty>";
        Output?.WriteLine($"MethodDesc 0x{md:X} name: '{name}'");
    }

    [Fact]
    public void GetMethodDescName_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;
        char[] buf = new char[256];
        HResult hr = Fixture.SosDac.GetMethodDescName(0, buf, out _);
        Output?.WriteLine($"GetMethodDescName(0): hr={hr}");
    }

    [Fact]
    public void GetMethodDescName_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;
        char[] buf = new char[256];
        HResult hr = Fixture.SosDac.GetMethodDescName(GarbageAddr, buf, out _);
        Output?.WriteLine($"GetMethodDescName(garbage): hr={hr}");
    }

    [Fact]
    public void GetMethodDescName_SmallBuffer()
    {
        if (SkipIfUnavailable()) return;
        ulong md = GetFirstMethodDesc();
        if (md == 0) { Output?.WriteLine("No MethodDesc found."); return; }

        char[] buf = new char[1];
        HResult hr = Fixture.SosDac.GetMethodDescName(md, buf, out uint needed);
        Output?.WriteLine($"GetMethodDescName(small buf): hr={hr}, needed={needed}");
    }

    // ====================================================================
    // GetMethodDescPtrFromFrame
    // ====================================================================

    [Fact]
    public void GetMethodDescPtrFromFrame_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetMethodDescPtrFromFrame(0, out ulong md);
        Output?.WriteLine($"GetMethodDescPtrFromFrame(0): hr={hr}, md=0x{md:X}");
    }

    [Fact]
    public void GetMethodDescPtrFromFrame_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetMethodDescPtrFromFrame(GarbageAddr, out ulong md);
        Output?.WriteLine($"GetMethodDescPtrFromFrame(garbage): hr={hr}, md=0x{md:X}");
    }

    [Fact]
    public void GetMethodDescPtrFromFrame_ValidThreadFrame()
    {
        if (SkipIfUnavailable()) return;
        ulong thread = GetFirstThread();
        if (thread == 0) { Output?.WriteLine("No thread found."); return; }

        HResult hr = Fixture.SosDac.GetThreadData(thread, out var data);
        Assert.True(hr.Succeeded, $"GetThreadData failed: {hr}");

        if (data.Frame == 0 || data.Frame == unchecked((ulong)-1))
        {
            Output?.WriteLine($"Thread 0x{thread:X} has no frames (Frame=0x{data.Frame:X})");
            return;
        }

        hr = Fixture.SosDac.GetMethodDescPtrFromFrame(data.Frame, out ulong md);
        Output?.WriteLine($"GetMethodDescPtrFromFrame(0x{data.Frame:X}): hr={hr}, md=0x{md:X}");
    }

    // ====================================================================
    // GetMethodDescFromToken
    // ====================================================================

    [Fact]
    public void GetMethodDescFromToken_Valid()
    {
        if (SkipIfUnavailable()) return;
        ulong module = GetFirstModule();
        if (module == 0) { Output?.WriteLine("No module found."); return; }

        HResult hr = Fixture.SosDac.GetMethodDescFromToken(module, 0x06000001, out ulong md);
        // Token 0x06000001 = first MethodDef; may not exist in all modules
        Output?.WriteLine($"GetMethodDescFromToken(0x{module:X}, 0x06000001): hr={hr}, md=0x{md:X}");
    }

    [Fact]
    public void GetMethodDescFromToken_ZeroModule()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetMethodDescFromToken(0, 0x06000001, out ulong md);
        Assert.False(hr.Succeeded, "GetMethodDescFromToken(0) should fail");
        Output?.WriteLine($"GetMethodDescFromToken(0): hr={hr}");
    }

    [Fact]
    public void GetMethodDescFromToken_GarbageModule()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetMethodDescFromToken(GarbageAddr, 0x06000001, out ulong md);
        Assert.False(hr.Succeeded, "GetMethodDescFromToken(garbage) should fail");
        Output?.WriteLine($"GetMethodDescFromToken(garbage): hr={hr}");
    }

    [Fact]
    public void GetMethodDescFromToken_InvalidToken()
    {
        if (SkipIfUnavailable()) return;
        ulong module = GetFirstModule();
        if (module == 0) { Output?.WriteLine("No module found."); return; }

        HResult hr = Fixture.SosDac.GetMethodDescFromToken(module, 0xFFFFFFFF, out ulong md);
        // Invalid token — should fail gracefully
        Output?.WriteLine($"GetMethodDescFromToken(valid, 0xFFFFFFFF): hr={hr}, md=0x{md:X}");
    }

    // ====================================================================
    // GetMethodDescTransparencyData
    // ====================================================================

    [Fact]
    public void GetMethodDescTransparencyData_Valid()
    {
        if (SkipIfUnavailable()) return;
        ulong md = GetFirstMethodDesc();
        if (md == 0) { Output?.WriteLine("No MethodDesc found."); return; }

        HResult hr = Fixture.SosDac.GetMethodDescTransparencyData(md, out var data);
        // May or may not be implemented in modern .NET — should not crash
        Output?.WriteLine($"GetMethodDescTransparencyData(0x{md:X}): hr={hr}, hasCritical={data.HasCriticalTransparentInfo}");
    }

    [Fact]
    public void GetMethodDescTransparencyData_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetMethodDescTransparencyData(0, out _);
        Output?.WriteLine($"GetMethodDescTransparencyData(0): hr={hr}");
    }

    [Fact]
    public void GetMethodDescTransparencyData_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetMethodDescTransparencyData(GarbageAddr, out _);
        Output?.WriteLine($"GetMethodDescTransparencyData(garbage): hr={hr}");
    }

    // ====================================================================
    // GetCodeHeaderData
    // ====================================================================

    [Fact]
    public void GetCodeHeaderData_Valid()
    {
        if (SkipIfUnavailable()) return;
        ulong ip = GetJittedIP();
        if (ip == 0) { Output?.WriteLine("No jitted IP found."); return; }

        HResult hr = Fixture.SosDac.GetCodeHeaderData(ip, out var data);
        Assert.True(hr.Succeeded, $"GetCodeHeaderData(0x{ip:X}) failed: {hr}");
        Assert.True(data.MethodDescPtr != 0, "MethodDescPtr should not be null");
        Assert.True(data.MethodStart != 0, "MethodStart should not be null");
        Output?.WriteLine($"CodeHeader for IP 0x{ip:X}: md=0x{data.MethodDescPtr:X}, start=0x{data.MethodStart:X}, size={data.MethodSize}, jitType={data.JITType}");
    }

    [Fact]
    public void GetCodeHeaderData_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetCodeHeaderData(0, out _);
        Assert.False(hr.Succeeded, "GetCodeHeaderData(0) should fail");
        Output?.WriteLine($"GetCodeHeaderData(0): hr={hr}");
    }

    [Fact]
    public void GetCodeHeaderData_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetCodeHeaderData(GarbageAddr, out _);
        Assert.False(hr.Succeeded, "GetCodeHeaderData(garbage) should fail");
        Output?.WriteLine($"GetCodeHeaderData(garbage): hr={hr}");
    }

    // ====================================================================
    // GetJitManagerList
    // ====================================================================

    [Fact]
    public void GetJitManagerList_Valid()
    {
        if (SkipIfUnavailable()) return;
        DacpJitManagerInfo[] managers = new DacpJitManagerInfo[16];
        HResult hr = Fixture.SosDac.GetJitManagerList(managers, out uint needed);
        Assert.True(hr.Succeeded, $"GetJitManagerList failed: {hr}");
        Output?.WriteLine($"JitManagerList: {needed} managers");
        for (uint i = 0; i < needed; i++)
            Output?.WriteLine($"  Manager[{i}]: addr=0x{managers[i].ManagerAddr:X}, codeType={managers[i].CodeType}");
    }

    [Fact]
    public void GetJitManagerList_EmptyBuffer()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetJitManagerList(Span<DacpJitManagerInfo>.Empty, out uint needed);
        // Should report needed count even with empty buffer
        Output?.WriteLine($"GetJitManagerList(empty): hr={hr}, needed={needed}");
    }

    // ====================================================================
    // GetJitHelperFunctionName
    // ====================================================================

    [Fact]
    public void GetJitHelperFunctionName_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;
        byte[] buf = new byte[256];
        HResult hr = Fixture.SosDac.GetJitHelperFunctionName(0, buf, out uint needed);
        Output?.WriteLine($"GetJitHelperFunctionName(0): hr={hr}, needed={needed}");
    }

    [Fact]
    public void GetJitHelperFunctionName_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;
        byte[] buf = new byte[256];
        HResult hr = Fixture.SosDac.GetJitHelperFunctionName(GarbageAddr, buf, out uint needed);
        Output?.WriteLine($"GetJitHelperFunctionName(garbage): hr={hr}, needed={needed}");
    }

    // ====================================================================
    // GetThreadpoolData
    // ====================================================================

    [Fact]
    public void GetThreadpoolData_Valid()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetThreadpoolData(out var data);
        // GetThreadpoolData returns E_NOTIMPL on some runtime builds (e.g., when managed threadpool is used)
        Output?.WriteLine($"ThreadpoolData: hr={hr}, numCPThreads={data.NumCPThreads}, numWorkingWorkerThreads={data.NumWorkingWorkerThreads}");
    }

    // ====================================================================
    // GetWorkRequestData
    // ====================================================================

    [Fact]
    public void GetWorkRequestData_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetWorkRequestData(0, out _);
        Output?.WriteLine($"GetWorkRequestData(0): hr={hr}");
    }

    [Fact]
    public void GetWorkRequestData_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetWorkRequestData(GarbageAddr, out _);
        Output?.WriteLine($"GetWorkRequestData(garbage): hr={hr}");
    }

    [Fact]
    public void GetWorkRequestData_FromThreadpool()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetThreadpoolData(out var tp);
        if (!hr.Succeeded)
        {
            Output?.WriteLine($"GetThreadpoolData returned {hr} — skipping (E_NOTIMPL on managed threadpool builds)");
            return;
        }

        if (tp.FirstUnmanagedWorkRequest == 0)
        {
            Output?.WriteLine("No work requests in threadpool.");
            return;
        }

        hr = Fixture.SosDac.GetWorkRequestData(tp.FirstUnmanagedWorkRequest, out var data);
        Assert.True(hr.Succeeded, $"GetWorkRequestData(0x{tp.FirstUnmanagedWorkRequest:X}) failed: {hr}");
        Output?.WriteLine($"WorkRequest 0x{tp.FirstUnmanagedWorkRequest:X}: func=0x{data.Function:X}, next=0x{data.NextWorkRequest:X}");
    }

    // ====================================================================
    // GetHillClimbingLogEntry
    // ====================================================================

    [Fact]
    public void GetHillClimbingLogEntry_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetHillClimbingLogEntry(0, out _);
        Output?.WriteLine($"GetHillClimbingLogEntry(0): hr={hr}");
    }

    [Fact]
    public void GetHillClimbingLogEntry_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetHillClimbingLogEntry(GarbageAddr, out _);
        Output?.WriteLine($"GetHillClimbingLogEntry(garbage): hr={hr}");
    }

    // ====================================================================
    // End-to-end walk: Threads → MethodDescs → CodeHeaders
    // ====================================================================

    [Fact]
    public void WalkModuleMethods_GetCodeHeaders()
    {
        if (SkipIfUnavailable()) return;
        ulong module = GetFirstModule();
        if (module == 0) { Output?.WriteLine("No module found."); return; }

        int methodsFound = 0;
        int jittedMethods = 0;
        int codeHeadersRetrieved = 0;

        // Probe method tokens 0x06000001..0x06000020
        for (uint i = 1; i <= 32; i++)
        {
            uint token = 0x06000000 | i;
            HResult hr = Fixture.SosDac.GetMethodDescFromToken(module, token, out ulong md);
            if (!hr.Succeeded || md == 0) continue;

            methodsFound++;
            hr = Fixture.SosDac.GetMethodDescData(md, 0, out var mdData);
            if (!hr.Succeeded) continue;

            if (mdData.HasNativeCode != 0 && mdData.NativeCodeAddr != 0)
            {
                jittedMethods++;
                hr = Fixture.SosDac.GetCodeHeaderData(mdData.NativeCodeAddr, out var codeHeader);
                if (hr.Succeeded)
                {
                    codeHeadersRetrieved++;
                    Assert.True(codeHeader.MethodDescPtr != 0, "CodeHeader should have a MethodDesc");
                    Assert.True(codeHeader.MethodSize > 0, "CodeHeader should have a non-zero size");
                }
            }
        }

        Output?.WriteLine($"Walk: {methodsFound} methods found, {jittedMethods} jitted, {codeHeadersRetrieved} code headers");
        Assert.True(methodsFound > 0, "Expected to find at least one method in the module");
    }

    [Fact]
    public void WalkJitManagers_GetCodeHeaps()
    {
        if (SkipIfUnavailable()) return;
        DacpJitManagerInfo[] managers = new DacpJitManagerInfo[16];
        HResult hr = Fixture.SosDac.GetJitManagerList(managers, out uint managerCount);
        Assert.True(hr.Succeeded, $"GetJitManagerList failed: {hr}");

        int totalHeaps = 0;
        for (uint i = 0; i < managerCount; i++)
        {
            DacpJitCodeHeapInfo[] heaps = new DacpJitCodeHeapInfo[64];
            hr = Fixture.SosDac.GetCodeHeapList(managers[i].ManagerAddr, heaps, out uint heapCount);
            Assert.True(hr.Succeeded, $"GetCodeHeapList(0x{managers[i].ManagerAddr:X}) failed: {hr}");
            totalHeaps += (int)heapCount;

            for (uint j = 0; j < heapCount; j++)
                Output?.WriteLine($"  Manager[{i}] Heap[{j}]: type={heaps[j].CodeHeapType}, addr=0x{heaps[j].LoaderHeapOrBaseAddr:X}");
        }

        Output?.WriteLine($"Total JIT code heaps: {totalHeaps}");
    }
}
