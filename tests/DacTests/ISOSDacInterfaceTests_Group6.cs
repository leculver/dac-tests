using System.Runtime.InteropServices;
using DacInterop;
using Xunit;
using Xunit.Abstractions;

namespace DacTests;

/// <summary>
/// Systematic tests for ISOSDacInterface — Group 6 (remaining methods):
///   TraverseModuleMap, GetClrWatsonBuckets, GetTLSIndex, GetDacModuleHandle,
///   GetRCWData, GetRCWInterfaces, GetCCWData, GetCCWInterfaces,
///   TraverseRCWCleanupList, GetStackReferences, GetRegisterName,
///   GetThreadAllocData, GetHeapAllocData,
///   GetFailedAssemblyList, GetPrivateBinPaths, GetAssemblyLocation,
///   GetAppDomainConfigFile, GetApplicationBase,
///   GetFailedAssemblyData, GetFailedAssemblyLocation, GetFailedAssemblyDisplayName
///
/// Each method is tested with:
///   1. Valid inputs (obtained by walking real data from the dump)
///   2. Zero/null address (should return E_INVALIDARG or E_FAIL, not crash)
///   3. Garbage address (should return error, not crash)
/// </summary>
public class ISOSDacInterfaceTests_Group6 : DacTestBase
{
    private const ulong GarbageAddr = 0xDEAD_BEEF_CAFE_BABEul;

    public ISOSDacInterfaceTests_Group6(DacTestFixture fixture, ITestOutputHelper output)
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

    private ulong GetFirstAssembly()
    {
        ulong domain = GetFirstAppDomain();
        if (domain == 0) return 0;

        ulong[] assemblies = new ulong[128];
        HResult hr = Fixture.SosDac.GetAssemblyList(domain, assemblies, out int asmCount);
        Assert.True(hr.Succeeded, $"GetAssemblyList failed: {hr}");
        return asmCount > 0 ? assemblies[0] : 0;
    }

    private uint GetFirstOSThreadID()
    {
        ulong thread = GetFirstThread();
        if (thread == 0) return 0;

        HResult hr = Fixture.SosDac.GetThreadData(thread, out var data);
        if (!hr.Succeeded) return 0;
        return data.OsThreadId;
    }

    // ====================================================================
    // TraverseModuleMap
    // ====================================================================

    [Fact]
    public void TraverseModuleMap_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;

        // mmt: 0=TypeDefToMT, 1=TypeRefToMT, 2=MethodDefToDesc, 3=FieldDefToDesc, etc.
        HResult hr = Fixture.SosDac.TraverseModuleMap(0, 0, IntPtr.Zero, IntPtr.Zero);
        Output?.WriteLine($"TraverseModuleMap(0, 0, null, null): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void TraverseModuleMap_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.TraverseModuleMap(0, GarbageAddr, IntPtr.Zero, IntPtr.Zero);
        Output?.WriteLine($"TraverseModuleMap(0, garbage, null, null): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void TraverseModuleMap_ValidModule_NullCallback()
    {
        if (SkipIfUnavailable()) return;

        ulong module = GetFirstModule();
        if (module == 0)
        {
            Output?.WriteLine("No module found — skipping");
            return;
        }

        // Try each module map type with null callback
        for (int mmt = 0; mmt <= 4; mmt++)
        {
            HResult hr = Fixture.SosDac.TraverseModuleMap(mmt, module, IntPtr.Zero, IntPtr.Zero);
            Output?.WriteLine($"TraverseModuleMap({mmt}, 0x{module:X}, null, null): hr={hr}");
        }
    }

    [Fact]
    public void TraverseModuleMap_InvalidMapType()
    {
        if (SkipIfUnavailable()) return;

        ulong module = GetFirstModule();
        if (module == 0)
        {
            Output?.WriteLine("No module found — skipping");
            return;
        }

        HResult hr = Fixture.SosDac.TraverseModuleMap(999, module, IntPtr.Zero, IntPtr.Zero);
        Output?.WriteLine($"TraverseModuleMap(999, valid, null, null): hr={hr}");
        // Should return error, not crash
    }

    // ====================================================================
    // GetClrWatsonBuckets
    // ====================================================================

    [Fact]
    public unsafe void GetClrWatsonBuckets_ZeroThread()
    {
        if (SkipIfUnavailable()) return;

        byte* buffer = stackalloc byte[256];
        HResult hr = Fixture.SosDac.GetClrWatsonBuckets(0, buffer);
        Output?.WriteLine($"GetClrWatsonBuckets(0): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public unsafe void GetClrWatsonBuckets_GarbageThread()
    {
        if (SkipIfUnavailable()) return;

        byte* buffer = stackalloc byte[256];
        HResult hr = Fixture.SosDac.GetClrWatsonBuckets(GarbageAddr, buffer);
        Output?.WriteLine($"GetClrWatsonBuckets(garbage): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public unsafe void GetClrWatsonBuckets_ValidThread()
    {
        if (SkipIfUnavailable()) return;

        ulong thread = GetFirstThread();
        if (thread == 0)
        {
            Output?.WriteLine("No thread found — skipping");
            return;
        }

        byte* buffer = stackalloc byte[256];
        HResult hr = Fixture.SosDac.GetClrWatsonBuckets(thread, buffer);
        Output?.WriteLine($"GetClrWatsonBuckets(0x{thread:X}): hr={hr}");
        // Watson buckets may not be available — E_FAIL is acceptable
    }

    [Fact]
    public unsafe void GetClrWatsonBuckets_NullBuffer()
    {
        if (SkipIfUnavailable()) return;

        ulong thread = GetFirstThread();
        if (thread == 0)
        {
            Output?.WriteLine("No thread found — skipping");
            return;
        }

        HResult hr = Fixture.SosDac.GetClrWatsonBuckets(thread, null);
        Output?.WriteLine($"GetClrWatsonBuckets(valid, null buffer): hr={hr}");
        // Should return error, not crash
    }

    // ====================================================================
    // GetTLSIndex
    // ====================================================================

    [Fact]
    public void GetTLSIndex_Valid()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetTLSIndex(out uint index);
        Output?.WriteLine($"GetTLSIndex: hr={hr}, index={index}");
        // TLS index may not be relevant on Linux, so E_FAIL is acceptable
    }

    // ====================================================================
    // GetDacModuleHandle
    // ====================================================================

    [Fact]
    public void GetDacModuleHandle_Valid()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetDacModuleHandle(out IntPtr handle);
        Output?.WriteLine($"GetDacModuleHandle: hr={hr}, handle=0x{handle:X}");
        if (hr.Succeeded)
        {
            Assert.True(handle != IntPtr.Zero, "DAC module handle should be non-null on success");
        }
    }

    // ====================================================================
    // GetRCWData
    // ====================================================================

    [Fact]
    public void GetRCWData_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetRCWData(0, out var data);
        Output?.WriteLine($"GetRCWData(0): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void GetRCWData_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetRCWData(GarbageAddr, out var data);
        Output?.WriteLine($"GetRCWData(garbage): hr={hr}");
        // Should return error, not crash
    }

    // ====================================================================
    // GetRCWInterfaces
    // ====================================================================

    [Fact]
    public void GetRCWInterfaces_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;

        DacpCOMInterfacePointerData[] interfaces = new DacpCOMInterfacePointerData[8];
        HResult hr = Fixture.SosDac.GetRCWInterfaces(0, interfaces, out uint needed);
        Output?.WriteLine($"GetRCWInterfaces(0): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void GetRCWInterfaces_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;

        DacpCOMInterfacePointerData[] interfaces = new DacpCOMInterfacePointerData[8];
        HResult hr = Fixture.SosDac.GetRCWInterfaces(GarbageAddr, interfaces, out uint needed);
        Output?.WriteLine($"GetRCWInterfaces(garbage): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void GetRCWInterfaces_EmptyBuffer()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetRCWInterfaces(0, Span<DacpCOMInterfacePointerData>.Empty, out uint needed);
        Output?.WriteLine($"GetRCWInterfaces(0, empty): hr={hr}, needed={needed}");
        // Should return error or count, not crash
    }

    // ====================================================================
    // GetCCWData
    // ====================================================================

    [Fact]
    public void GetCCWData_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetCCWData(0, out var data);
        Output?.WriteLine($"GetCCWData(0): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void GetCCWData_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetCCWData(GarbageAddr, out var data);
        Output?.WriteLine($"GetCCWData(garbage): hr={hr}");
        // Should return error, not crash
    }

    // ====================================================================
    // GetCCWInterfaces
    // ====================================================================

    [Fact]
    public void GetCCWInterfaces_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;

        DacpCOMInterfacePointerData[] interfaces = new DacpCOMInterfacePointerData[8];
        HResult hr = Fixture.SosDac.GetCCWInterfaces(0, interfaces, out uint needed);
        Output?.WriteLine($"GetCCWInterfaces(0): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void GetCCWInterfaces_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;

        DacpCOMInterfacePointerData[] interfaces = new DacpCOMInterfacePointerData[8];
        HResult hr = Fixture.SosDac.GetCCWInterfaces(GarbageAddr, interfaces, out uint needed);
        Output?.WriteLine($"GetCCWInterfaces(garbage): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void GetCCWInterfaces_EmptyBuffer()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetCCWInterfaces(0, Span<DacpCOMInterfacePointerData>.Empty, out uint needed);
        Output?.WriteLine($"GetCCWInterfaces(0, empty): hr={hr}, needed={needed}");
        // Should return error or count, not crash
    }

    // ====================================================================
    // TraverseRCWCleanupList
    // ====================================================================

    [Fact]
    public void TraverseRCWCleanupList_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.TraverseRCWCleanupList(0, IntPtr.Zero, IntPtr.Zero);
        Output?.WriteLine($"TraverseRCWCleanupList(0, null, null): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void TraverseRCWCleanupList_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.TraverseRCWCleanupList(GarbageAddr, IntPtr.Zero, IntPtr.Zero);
        Output?.WriteLine($"TraverseRCWCleanupList(garbage, null, null): hr={hr}");
        // Should return error, not crash
    }

    // ====================================================================
    // GetStackReferences
    // ====================================================================

    [Fact]
    public void GetStackReferences_ValidThread()
    {
        if (SkipIfUnavailable()) return;

        uint osThreadId = GetFirstOSThreadID();
        if (osThreadId == 0)
        {
            Output?.WriteLine("No OS thread ID found — skipping");
            return;
        }

        HResult hr = Fixture.SosDac.GetStackReferences(osThreadId, out IntPtr enumRef);
        Output?.WriteLine($"GetStackReferences(tid={osThreadId}): hr={hr}, enum=0x{enumRef:X}");
        if (hr.Succeeded && enumRef != IntPtr.Zero)
            Marshal.Release(enumRef);
    }

    [Fact]
    public void GetStackReferences_ZeroThread()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetStackReferences(0, out IntPtr enumRef);
        Output?.WriteLine($"GetStackReferences(0): hr={hr}");
        if (hr.Succeeded && enumRef != IntPtr.Zero)
            Marshal.Release(enumRef);
    }

    [Fact]
    public void GetStackReferences_InvalidThread()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetStackReferences(0xDEAD, out IntPtr enumRef);
        Output?.WriteLine($"GetStackReferences(0xDEAD): hr={hr}");
        if (hr.Succeeded && enumRef != IntPtr.Zero)
            Marshal.Release(enumRef);
    }

    // ====================================================================
    // GetRegisterName
    // ====================================================================

    [Fact]
    public void GetRegisterName_ValidRegisters()
    {
        if (SkipIfUnavailable()) return;

        // On x64 Linux, register indices typically go from 0 to ~30
        char[] buffer = new char[128];
        for (int reg = 0; reg < 30; reg++)
        {
            HResult hr = Fixture.SosDac.GetRegisterName(reg, buffer, out uint needed);
            if (hr.Succeeded && needed > 0)
            {
                string name = new string(buffer, 0, (int)(needed - 1)); // -1 for null terminator
                Output?.WriteLine($"Register[{reg}] = \"{name}\"");
            }
            else
            {
                Output?.WriteLine($"Register[{reg}]: hr={hr}");
            }
        }
    }

    [Fact]
    public void GetRegisterName_NegativeIndex()
    {
        if (SkipIfUnavailable()) return;

        char[] buffer = new char[128];
        HResult hr = Fixture.SosDac.GetRegisterName(-1, buffer, out uint needed);
        Output?.WriteLine($"GetRegisterName(-1): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void GetRegisterName_LargeIndex()
    {
        if (SkipIfUnavailable()) return;

        char[] buffer = new char[128];
        HResult hr = Fixture.SosDac.GetRegisterName(int.MaxValue, buffer, out uint needed);
        Output?.WriteLine($"GetRegisterName(MaxValue): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void GetRegisterName_SmallBuffer()
    {
        if (SkipIfUnavailable()) return;

        char[] buffer = new char[2]; // too small for most names
        HResult hr = Fixture.SosDac.GetRegisterName(0, buffer, out uint needed);
        Output?.WriteLine($"GetRegisterName(0, small buffer): hr={hr}, needed={needed}");
        // Should indicate the needed size or return error, not crash
    }

    [Fact]
    public void GetRegisterName_EmptyBuffer()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetRegisterName(0, Span<char>.Empty, out uint needed);
        Output?.WriteLine($"GetRegisterName(0, empty): hr={hr}, needed={needed}");
        // Should report needed size, not crash
    }

    // ====================================================================
    // GetThreadAllocData
    // ====================================================================

    [Fact]
    public void GetThreadAllocData_Valid()
    {
        if (SkipIfUnavailable()) return;

        ulong thread = GetFirstThread();
        if (thread == 0)
        {
            Output?.WriteLine("No thread found — skipping");
            return;
        }

        HResult hr = Fixture.SosDac.GetThreadAllocData(thread, out var data);
        Output?.WriteLine($"GetThreadAllocData(0x{thread:X}): hr={hr}");
        if (hr.Succeeded)
        {
            Output?.WriteLine($"  AllocBytes=0x{data.AllocBytes:X}, AllocBytesLoh=0x{data.AllocBytesLoh:X}");
        }
    }

    [Fact]
    public void GetThreadAllocData_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetThreadAllocData(0, out var data);
        Output?.WriteLine($"GetThreadAllocData(0): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void GetThreadAllocData_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetThreadAllocData(GarbageAddr, out var data);
        Output?.WriteLine($"GetThreadAllocData(garbage): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void GetThreadAllocData_WalkAllThreads()
    {
        if (SkipIfUnavailable()) return;

        ulong thread = GetFirstThread();
        int count = 0;
        int succeeded = 0;

        while (thread != 0 && count < 100)
        {
            HResult hr = Fixture.SosDac.GetThreadAllocData(thread, out var allocData);
            if (hr.Succeeded) succeeded++;

            hr = Fixture.SosDac.GetThreadData(thread, out var tData);
            if (!hr.Succeeded) break;
            thread = tData.NextThread;
            count++;
        }
        Output?.WriteLine($"Walked {count} threads — GetThreadAllocData succeeded for {succeeded}");
    }

    // ====================================================================
    // GetHeapAllocData
    // ====================================================================

    [Fact]
    public void GetHeapAllocData_Valid()
    {
        if (SkipIfUnavailable()) return;

        DacpGenerationAllocData[] data = new DacpGenerationAllocData[8];
        HResult hr = Fixture.SosDac.GetHeapAllocData(data, out uint needed);
        Output?.WriteLine($"GetHeapAllocData: hr={hr}, needed={needed}");
        if (hr.Succeeded)
        {
            for (int i = 0; i < (int)Math.Min(needed, 8); i++)
            {
                for (int gen = 0; gen < 4; gen++)
                {
                    var alloc = data[i].GetAllocData(gen);
                    if (alloc.AllocBytes != 0 || alloc.AllocBytesLoh != 0)
                    {
                        Output?.WriteLine($"  Heap[{i}].Gen{gen}: AllocBytes=0x{alloc.AllocBytes:X}, AllocBytesLoh=0x{alloc.AllocBytesLoh:X}");
                    }
                }
            }
        }
    }

    [Fact]
    public void GetHeapAllocData_EmptyBuffer()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetHeapAllocData(Span<DacpGenerationAllocData>.Empty, out uint needed);
        Output?.WriteLine($"GetHeapAllocData(empty): hr={hr}, needed={needed}");
        // Should report count, not crash
    }

    // ====================================================================
    // GetFailedAssemblyList
    // ====================================================================

    [Fact]
    public void GetFailedAssemblyList_Valid()
    {
        if (SkipIfUnavailable()) return;

        ulong domain = GetFirstAppDomain();
        if (domain == 0)
        {
            Output?.WriteLine("No app domain found — skipping");
            return;
        }

        ulong[] values = new ulong[32];
        HResult hr = Fixture.SosDac.GetFailedAssemblyList(domain, values, out uint needed);
        Output?.WriteLine($"GetFailedAssemblyList(0x{domain:X}): hr={hr}, needed={needed}");
        // Typically 0 failed assemblies in a simple dump
    }

    [Fact]
    public void GetFailedAssemblyList_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;

        ulong[] values = new ulong[8];
        HResult hr = Fixture.SosDac.GetFailedAssemblyList(0, values, out uint needed);
        Output?.WriteLine($"GetFailedAssemblyList(0): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void GetFailedAssemblyList_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;

        ulong[] values = new ulong[8];
        HResult hr = Fixture.SosDac.GetFailedAssemblyList(GarbageAddr, values, out uint needed);
        Output?.WriteLine($"GetFailedAssemblyList(garbage): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void GetFailedAssemblyList_EmptyBuffer()
    {
        if (SkipIfUnavailable()) return;

        ulong domain = GetFirstAppDomain();
        if (domain == 0)
        {
            Output?.WriteLine("No app domain found — skipping");
            return;
        }

        HResult hr = Fixture.SosDac.GetFailedAssemblyList(domain, Span<ulong>.Empty, out uint needed);
        Output?.WriteLine($"GetFailedAssemblyList(valid, empty): hr={hr}, needed={needed}");
        // Should report count, not crash
    }

    // ====================================================================
    // GetPrivateBinPaths
    // ====================================================================

    [Fact]
    public void GetPrivateBinPaths_Valid()
    {
        if (SkipIfUnavailable()) return;

        ulong domain = GetFirstAppDomain();
        if (domain == 0)
        {
            Output?.WriteLine("No app domain found — skipping");
            return;
        }

        char[] paths = new char[1024];
        HResult hr = Fixture.SosDac.GetPrivateBinPaths(domain, paths, out uint needed);
        Output?.WriteLine($"GetPrivateBinPaths(0x{domain:X}): hr={hr}, needed={needed}");
        if (hr.Succeeded && needed > 1)
        {
            string path = new string(paths, 0, (int)(needed - 1));
            Output?.WriteLine($"  Paths: \"{path}\"");
        }
    }

    [Fact]
    public void GetPrivateBinPaths_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;

        char[] paths = new char[256];
        HResult hr = Fixture.SosDac.GetPrivateBinPaths(0, paths, out uint needed);
        Output?.WriteLine($"GetPrivateBinPaths(0): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void GetPrivateBinPaths_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;

        char[] paths = new char[256];
        HResult hr = Fixture.SosDac.GetPrivateBinPaths(GarbageAddr, paths, out uint needed);
        Output?.WriteLine($"GetPrivateBinPaths(garbage): hr={hr}");
        // Should return error, not crash
    }

    // ====================================================================
    // GetAssemblyLocation
    // ====================================================================

    [Fact]
    public void GetAssemblyLocation_Valid()
    {
        if (SkipIfUnavailable()) return;

        ulong assembly = GetFirstAssembly();
        if (assembly == 0)
        {
            Output?.WriteLine("No assembly found — skipping");
            return;
        }

        char[] location = new char[1024];
        HResult hr = Fixture.SosDac.GetAssemblyLocation(assembly, location, out uint needed);
        Output?.WriteLine($"GetAssemblyLocation(0x{assembly:X}): hr={hr}, needed={needed}");
        if (hr.Succeeded && needed > 1)
        {
            string loc = new string(location, 0, (int)(needed - 1));
            Output?.WriteLine($"  Location: \"{loc}\"");
        }
    }

    [Fact]
    public void GetAssemblyLocation_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;

        char[] location = new char[256];
        HResult hr = Fixture.SosDac.GetAssemblyLocation(0, location, out uint needed);
        Output?.WriteLine($"GetAssemblyLocation(0): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void GetAssemblyLocation_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;

        char[] location = new char[256];
        HResult hr = Fixture.SosDac.GetAssemblyLocation(GarbageAddr, location, out uint needed);
        Output?.WriteLine($"GetAssemblyLocation(garbage): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void GetAssemblyLocation_SmallBuffer()
    {
        if (SkipIfUnavailable()) return;

        ulong assembly = GetFirstAssembly();
        if (assembly == 0)
        {
            Output?.WriteLine("No assembly found — skipping");
            return;
        }

        char[] location = new char[2];
        HResult hr = Fixture.SosDac.GetAssemblyLocation(assembly, location, out uint needed);
        Output?.WriteLine($"GetAssemblyLocation(valid, small buffer): hr={hr}, needed={needed}");
        // Should indicate needed size or return error, not crash
    }

    // ====================================================================
    // GetAppDomainConfigFile
    // ====================================================================

    [Fact]
    public void GetAppDomainConfigFile_Valid()
    {
        if (SkipIfUnavailable()) return;

        ulong domain = GetFirstAppDomain();
        if (domain == 0)
        {
            Output?.WriteLine("No app domain found — skipping");
            return;
        }

        char[] configFile = new char[1024];
        HResult hr = Fixture.SosDac.GetAppDomainConfigFile(domain, configFile, out uint needed);
        Output?.WriteLine($"GetAppDomainConfigFile(0x{domain:X}): hr={hr}, needed={needed}");
        if (hr.Succeeded && needed > 1)
        {
            string cfg = new string(configFile, 0, (int)(needed - 1));
            Output?.WriteLine($"  ConfigFile: \"{cfg}\"");
        }
    }

    [Fact]
    public void GetAppDomainConfigFile_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;

        char[] configFile = new char[256];
        HResult hr = Fixture.SosDac.GetAppDomainConfigFile(0, configFile, out uint needed);
        Output?.WriteLine($"GetAppDomainConfigFile(0): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void GetAppDomainConfigFile_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;

        char[] configFile = new char[256];
        HResult hr = Fixture.SosDac.GetAppDomainConfigFile(GarbageAddr, configFile, out uint needed);
        Output?.WriteLine($"GetAppDomainConfigFile(garbage): hr={hr}");
        // Should return error, not crash
    }

    // ====================================================================
    // GetApplicationBase
    // ====================================================================

    [Fact]
    public void GetApplicationBase_Valid()
    {
        if (SkipIfUnavailable()) return;

        ulong domain = GetFirstAppDomain();
        if (domain == 0)
        {
            Output?.WriteLine("No app domain found — skipping");
            return;
        }

        char[] basePath = new char[1024];
        HResult hr = Fixture.SosDac.GetApplicationBase(domain, basePath, out uint needed);
        Output?.WriteLine($"GetApplicationBase(0x{domain:X}): hr={hr}, needed={needed}");
        if (hr.Succeeded && needed > 1)
        {
            string path = new string(basePath, 0, (int)(needed - 1));
            Output?.WriteLine($"  ApplicationBase: \"{path}\"");
        }
    }

    [Fact]
    public void GetApplicationBase_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;

        char[] basePath = new char[256];
        HResult hr = Fixture.SosDac.GetApplicationBase(0, basePath, out uint needed);
        Output?.WriteLine($"GetApplicationBase(0): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void GetApplicationBase_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;

        char[] basePath = new char[256];
        HResult hr = Fixture.SosDac.GetApplicationBase(GarbageAddr, basePath, out uint needed);
        Output?.WriteLine($"GetApplicationBase(garbage): hr={hr}");
        // Should return error, not crash
    }

    // ====================================================================
    // GetFailedAssemblyData
    // ====================================================================

    [Fact]
    public void GetFailedAssemblyData_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetFailedAssemblyData(0, out uint context, out int result);
        Output?.WriteLine($"GetFailedAssemblyData(0): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void GetFailedAssemblyData_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;

        HResult hr = Fixture.SosDac.GetFailedAssemblyData(GarbageAddr, out uint context, out int result);
        Output?.WriteLine($"GetFailedAssemblyData(garbage): hr={hr}");
        // Should return error, not crash
    }

    // ====================================================================
    // GetFailedAssemblyLocation
    // ====================================================================

    [Fact]
    public void GetFailedAssemblyLocation_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;

        char[] location = new char[256];
        HResult hr = Fixture.SosDac.GetFailedAssemblyLocation(0, location, out uint needed);
        Output?.WriteLine($"GetFailedAssemblyLocation(0): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void GetFailedAssemblyLocation_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;

        char[] location = new char[256];
        HResult hr = Fixture.SosDac.GetFailedAssemblyLocation(GarbageAddr, location, out uint needed);
        Output?.WriteLine($"GetFailedAssemblyLocation(garbage): hr={hr}");
        // Should return error, not crash
    }

    // ====================================================================
    // GetFailedAssemblyDisplayName
    // ====================================================================

    [Fact]
    public void GetFailedAssemblyDisplayName_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;

        char[] name = new char[256];
        HResult hr = Fixture.SosDac.GetFailedAssemblyDisplayName(0, name, out uint needed);
        Output?.WriteLine($"GetFailedAssemblyDisplayName(0): hr={hr}");
        // Should return error, not crash
    }

    [Fact]
    public void GetFailedAssemblyDisplayName_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;

        char[] name = new char[256];
        HResult hr = Fixture.SosDac.GetFailedAssemblyDisplayName(GarbageAddr, name, out uint needed);
        Output?.WriteLine($"GetFailedAssemblyDisplayName(garbage): hr={hr}");
        // Should return error, not crash
    }
}
