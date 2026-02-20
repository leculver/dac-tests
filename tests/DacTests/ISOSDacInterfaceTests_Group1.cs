using DacInterop;
using Xunit;
using Xunit.Abstractions;

namespace DacTests;

/// <summary>
/// Systematic tests for ISOSDacInterface — Group 1:
///   GetThreadStoreData, GetAppDomain*, GetAssembly*, GetModule*, GetILForModule
///
/// Each method is tested with:
///   1. Valid inputs (obtained by walking real data from the dump)
///   2. Zero/null address (should return E_INVALIDARG or E_FAIL, not crash)
///   3. Garbage address (should return error, not crash)
/// </summary>
public class ISOSDacInterfaceTests_Group1 : DacTestBase
{
    // A garbage address unlikely to be valid in any dump
    private const ulong GarbageAddr = 0xDEAD_BEEF_CAFE_BABEul;

    public ISOSDacInterfaceTests_Group1(DacTestFixture fixture, ITestOutputHelper output)
        : base(fixture, output) { }

    // ====================================================================
    // Helpers: retrieve valid addresses from the dump for use in later tests
    // ====================================================================

    private DacpThreadStoreData GetThreadStore()
    {
        HResult hr = Fixture.SosDac.GetThreadStoreData(out var data);
        Assert.True(hr.Succeeded, $"GetThreadStoreData prerequisite failed: {hr}");
        return data;
    }

    private DacpAppDomainStoreData GetAppDomainStore()
    {
        HResult hr = Fixture.SosDac.GetAppDomainStoreData(out var data);
        Assert.True(hr.Succeeded, $"GetAppDomainStoreData prerequisite failed: {hr}");
        return data;
    }

    private ulong GetFirstAppDomain()
    {
        var store = GetAppDomainStore();
        if (store.DomainCount == 0)
            return 0;

        ulong[] domains = new ulong[store.DomainCount];
        HResult hr = Fixture.SosDac.GetAppDomainList(domains, out uint needed);
        Assert.True(hr.Succeeded, $"GetAppDomainList prerequisite failed: {hr}");
        Assert.True(needed > 0, "Expected at least one app domain");
        return domains[0];
    }

    private ulong GetFirstAssembly()
    {
        ulong appDomain = GetFirstAppDomain();
        if (appDomain == 0) return 0;

        ulong[] assemblies = new ulong[64];
        HResult hr = Fixture.SosDac.GetAssemblyList(appDomain, assemblies, out int needed);
        Assert.True(hr.Succeeded, $"GetAssemblyList prerequisite failed: {hr}");
        if (needed == 0) return 0;
        return assemblies[0];
    }

    private ulong GetFirstModule()
    {
        ulong assembly = GetFirstAssembly();
        if (assembly == 0) return 0;

        ulong[] modules = new ulong[16];
        HResult hr = Fixture.SosDac.GetAssemblyModuleList(assembly, modules, out uint needed);
        Assert.True(hr.Succeeded, $"GetAssemblyModuleList prerequisite failed: {hr}");
        if (needed == 0) return 0;
        return modules[0];
    }

    // ====================================================================
    // ThreadStore
    // ====================================================================

    [Fact]
    public void GetThreadStoreData_Valid()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetThreadStoreData(out var data);
        Assert.True(hr.Succeeded, $"GetThreadStoreData failed: {hr}");
        Assert.True(data.ThreadCount > 0, "Expected at least one thread");
        Assert.True(data.FirstThread != 0, "FirstThread should not be null");
        Output?.WriteLine($"ThreadStore: count={data.ThreadCount}, first=0x{data.FirstThread:X}");
    }

    // ====================================================================
    // AppDomainStoreData
    // ====================================================================

    [Fact]
    public void GetAppDomainStoreData_Valid()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetAppDomainStoreData(out var data);
        Assert.True(hr.Succeeded, $"GetAppDomainStoreData failed: {hr}");
        Assert.True(data.SystemDomain != 0, "SystemDomain should not be null");
        Output?.WriteLine($"AppDomainStore: count={data.DomainCount}, shared=0x{data.SharedDomain:X}, system=0x{data.SystemDomain:X}");
    }

    // ====================================================================
    // AppDomainList
    // ====================================================================

    [Fact]
    public void GetAppDomainList_Valid()
    {
        if (SkipIfUnavailable()) return;
        var store = GetAppDomainStore();
        if (store.DomainCount == 0)
        {
            Output?.WriteLine("No app domains to enumerate.");
            return;
        }

        ulong[] domains = new ulong[store.DomainCount];
        HResult hr = Fixture.SosDac.GetAppDomainList(domains, out uint needed);
        Assert.True(hr.Succeeded, $"GetAppDomainList failed: {hr}");
        Assert.True(needed > 0, "Should have at least one domain");
        for (int i = 0; i < needed; i++)
            Assert.True(domains[i] != 0, $"Domain[{i}] should not be null");
        Output?.WriteLine($"Got {needed} app domains");
    }

    [Fact]
    public void GetAppDomainList_EmptyBuffer()
    {
        if (SkipIfUnavailable()) return;
        // Pass a zero-length buffer; should still report needed count
        HResult hr = Fixture.SosDac.GetAppDomainList(Span<ulong>.Empty, out uint needed);
        // May succeed or fail gracefully — should not crash
        Output?.WriteLine($"GetAppDomainList(empty): hr={hr}, needed={needed}");
    }

    // ====================================================================
    // AppDomainData
    // ====================================================================

    [Fact]
    public void GetAppDomainData_Valid()
    {
        if (SkipIfUnavailable()) return;
        ulong domain = GetFirstAppDomain();
        if (domain == 0) { Output?.WriteLine("No app domain found."); return; }

        HResult hr = Fixture.SosDac.GetAppDomainData(domain, out var data);
        Assert.True(hr.Succeeded, $"GetAppDomainData(0x{domain:X}) failed: {hr}");
        Output?.WriteLine($"AppDomain 0x{domain:X}: assemblies={data.AssemblyCount}, id={data.AppDomainPtr:X}");
    }

    [Fact]
    public void GetAppDomainData_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetAppDomainData(0, out _);
        Assert.False(hr.Succeeded, "GetAppDomainData(0) should fail");
        Output?.WriteLine($"GetAppDomainData(0): hr={hr}");
    }

    [Fact]
    public void GetAppDomainData_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetAppDomainData(GarbageAddr, out _);
        Assert.False(hr.Succeeded, "GetAppDomainData(garbage) should fail");
        Output?.WriteLine($"GetAppDomainData(garbage): hr={hr}");
    }

    [Fact]
    public void GetAppDomainData_SystemDomain()
    {
        if (SkipIfUnavailable()) return;
        var store = GetAppDomainStore();
        HResult hr = Fixture.SosDac.GetAppDomainData(store.SystemDomain, out var data);
        Assert.True(hr.Succeeded, $"GetAppDomainData(SystemDomain) failed: {hr}");
        Output?.WriteLine($"SystemDomain 0x{store.SystemDomain:X}: assemblies={data.AssemblyCount}");
    }

    // ====================================================================
    // AppDomainName
    // ====================================================================

    [Fact]
    public void GetAppDomainName_Valid()
    {
        if (SkipIfUnavailable()) return;
        ulong domain = GetFirstAppDomain();
        if (domain == 0) { Output?.WriteLine("No app domain found."); return; }

        char[] buf = new char[256];
        HResult hr = Fixture.SosDac.GetAppDomainName(domain, buf, out uint needed);
        Assert.True(hr.Succeeded, $"GetAppDomainName failed: {hr}");
        string name = needed > 0 ? new string(buf, 0, (int)Math.Min(needed - 1, buf.Length)) : "<empty>";
        Output?.WriteLine($"AppDomain 0x{domain:X} name: '{name}'");
    }

    [Fact]
    public void GetAppDomainName_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;
        char[] buf = new char[256];
        HResult hr = Fixture.SosDac.GetAppDomainName(0, buf, out _);
        // Should fail, not crash
        Output?.WriteLine($"GetAppDomainName(0): hr={hr}");
    }

    [Fact]
    public void GetAppDomainName_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;
        char[] buf = new char[256];
        HResult hr = Fixture.SosDac.GetAppDomainName(GarbageAddr, buf, out _);
        Output?.WriteLine($"GetAppDomainName(garbage): hr={hr}");
    }

    [Fact]
    public void GetAppDomainName_SmallBuffer()
    {
        if (SkipIfUnavailable()) return;
        ulong domain = GetFirstAppDomain();
        if (domain == 0) { Output?.WriteLine("No app domain found."); return; }

        char[] buf = new char[1]; // too small
        HResult hr = Fixture.SosDac.GetAppDomainName(domain, buf, out uint needed);
        // Should report needed size even with small buffer
        Output?.WriteLine($"GetAppDomainName(small buf): hr={hr}, needed={needed}");
    }

    // ====================================================================
    // DomainFromContext
    // ====================================================================

    [Fact]
    public void GetDomainFromContext_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetDomainFromContext(0, out _);
        Output?.WriteLine($"GetDomainFromContext(0): hr={hr}");
    }

    [Fact]
    public void GetDomainFromContext_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetDomainFromContext(GarbageAddr, out _);
        Output?.WriteLine($"GetDomainFromContext(garbage): hr={hr}");
    }

    // ====================================================================
    // AssemblyList
    // ====================================================================

    [Fact]
    public void GetAssemblyList_Valid()
    {
        if (SkipIfUnavailable()) return;
        ulong domain = GetFirstAppDomain();
        if (domain == 0) { Output?.WriteLine("No app domain found."); return; }

        ulong[] assemblies = new ulong[128];
        HResult hr = Fixture.SosDac.GetAssemblyList(domain, assemblies, out int needed);
        Assert.True(hr.Succeeded, $"GetAssemblyList failed: {hr}");
        Assert.True(needed > 0, "Expected at least one assembly");
        Output?.WriteLine($"AppDomain 0x{domain:X}: {needed} assemblies");
        for (int i = 0; i < Math.Min(needed, 5); i++)
            Output?.WriteLine($"  Assembly[{i}]=0x{assemblies[i]:X}");
    }

    [Fact]
    public void GetAssemblyList_ZeroDomain()
    {
        if (SkipIfUnavailable()) return;
        ulong[] assemblies = new ulong[16];
        HResult hr = Fixture.SosDac.GetAssemblyList(0, assemblies, out _);
        Output?.WriteLine($"GetAssemblyList(0): hr={hr}");
    }

    [Fact]
    public void GetAssemblyList_GarbageDomain()
    {
        if (SkipIfUnavailable()) return;
        ulong[] assemblies = new ulong[16];
        HResult hr = Fixture.SosDac.GetAssemblyList(GarbageAddr, assemblies, out _);
        Output?.WriteLine($"GetAssemblyList(garbage): hr={hr}");
    }

    [Fact]
    public void GetAssemblyList_SystemDomain()
    {
        if (SkipIfUnavailable()) return;
        var store = GetAppDomainStore();
        ulong[] assemblies = new ulong[128];
        HResult hr = Fixture.SosDac.GetAssemblyList(store.SystemDomain, assemblies, out int needed);
        // SystemDomain may return E_INVALIDARG on some builds — this is acceptable
        Output?.WriteLine($"SystemDomain: hr={hr}, {needed} assemblies");
    }

    // ====================================================================
    // AssemblyData
    // ====================================================================

    [Fact]
    public void GetAssemblyData_Valid()
    {
        if (SkipIfUnavailable()) return;
        ulong domain = GetFirstAppDomain();
        ulong assembly = GetFirstAssembly();
        if (assembly == 0) { Output?.WriteLine("No assembly found."); return; }

        HResult hr = Fixture.SosDac.GetAssemblyData(domain, assembly, out var data);
        Assert.True(hr.Succeeded, $"GetAssemblyData failed: {hr}");
        Output?.WriteLine($"Assembly 0x{assembly:X}: parentDomain=0x{data.ParentDomain:X}, modules={data.ModuleCount}");
    }

    [Fact]
    public void GetAssemblyData_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetAssemblyData(0, 0, out _);
        Assert.False(hr.Succeeded, "GetAssemblyData(0,0) should fail");
        Output?.WriteLine($"GetAssemblyData(0,0): hr={hr}");
    }

    [Fact]
    public void GetAssemblyData_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetAssemblyData(0, GarbageAddr, out _);
        Assert.False(hr.Succeeded, "GetAssemblyData(garbage) should fail");
        Output?.WriteLine($"GetAssemblyData(garbage): hr={hr}");
    }

    [Fact]
    public void GetAssemblyData_ZeroDomainValidAssembly()
    {
        if (SkipIfUnavailable()) return;
        ulong assembly = GetFirstAssembly();
        if (assembly == 0) { Output?.WriteLine("No assembly found."); return; }

        // Pass 0 as baseDomainPtr — DAC should still work (uses assembly's internal domain)
        HResult hr = Fixture.SosDac.GetAssemblyData(0, assembly, out var data);
        Output?.WriteLine($"GetAssemblyData(0, 0x{assembly:X}): hr={hr}, modules={data.ModuleCount}");
    }

    // ====================================================================
    // AssemblyName
    // ====================================================================

    [Fact]
    public void GetAssemblyName_Valid()
    {
        if (SkipIfUnavailable()) return;
        ulong assembly = GetFirstAssembly();
        if (assembly == 0) { Output?.WriteLine("No assembly found."); return; }

        char[] buf = new char[512];
        HResult hr = Fixture.SosDac.GetAssemblyName(assembly, buf, out uint needed);
        Assert.True(hr.Succeeded, $"GetAssemblyName failed: {hr}");
        string name = needed > 0 ? new string(buf, 0, (int)Math.Min(needed - 1, buf.Length)) : "<empty>";
        Output?.WriteLine($"Assembly 0x{assembly:X} name: '{name}'");
    }

    [Fact]
    public void GetAssemblyName_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;
        char[] buf = new char[256];
        HResult hr = Fixture.SosDac.GetAssemblyName(0, buf, out _);
        Output?.WriteLine($"GetAssemblyName(0): hr={hr}");
    }

    [Fact]
    public void GetAssemblyName_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;
        char[] buf = new char[256];
        HResult hr = Fixture.SosDac.GetAssemblyName(GarbageAddr, buf, out _);
        Output?.WriteLine($"GetAssemblyName(garbage): hr={hr}");
    }

    [Fact]
    public void GetAssemblyName_SmallBuffer()
    {
        if (SkipIfUnavailable()) return;
        ulong assembly = GetFirstAssembly();
        if (assembly == 0) { Output?.WriteLine("No assembly found."); return; }

        char[] buf = new char[1];
        HResult hr = Fixture.SosDac.GetAssemblyName(assembly, buf, out uint needed);
        Output?.WriteLine($"GetAssemblyName(small buf): hr={hr}, needed={needed}");
    }

    // ====================================================================
    // Module (GetModule — returns IXCLRDataModule*)
    // ====================================================================

    [Fact]
    public void GetModule_Valid()
    {
        if (SkipIfUnavailable()) return;
        ulong moduleAddr = GetFirstModule();
        if (moduleAddr == 0) { Output?.WriteLine("No module found."); return; }

        HResult hr = Fixture.SosDac.GetModule(moduleAddr, out IntPtr mod);
        Assert.True(hr.Succeeded, $"GetModule failed: {hr}");
        Assert.True(mod != IntPtr.Zero, "Module pointer should not be null");
        // Release the returned COM object
        if (mod != IntPtr.Zero)
            ComHelpers.Release(mod);
        Output?.WriteLine($"GetModule(0x{moduleAddr:X}): got IXCLRDataModule at 0x{mod:X}");
    }

    [Fact]
    public void GetModule_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetModule(0, out IntPtr mod);
        Assert.False(hr.Succeeded, "GetModule(0) should fail");
        if (mod != IntPtr.Zero) ComHelpers.Release(mod);
        Output?.WriteLine($"GetModule(0): hr={hr}");
    }

    [Fact]
    public void GetModule_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetModule(GarbageAddr, out IntPtr mod);
        Assert.False(hr.Succeeded, "GetModule(garbage) should fail");
        if (mod != IntPtr.Zero) ComHelpers.Release(mod);
        Output?.WriteLine($"GetModule(garbage): hr={hr}");
    }

    // ====================================================================
    // ModuleData
    // ====================================================================

    [Fact]
    public void GetModuleData_Valid()
    {
        if (SkipIfUnavailable()) return;
        ulong moduleAddr = GetFirstModule();
        if (moduleAddr == 0) { Output?.WriteLine("No module found."); return; }

        HResult hr = Fixture.SosDac.GetModuleData(moduleAddr, out var data);
        Assert.True(hr.Succeeded, $"GetModuleData failed: {hr}");
        Output?.WriteLine($"Module 0x{moduleAddr:X}: assembly=0x{data.Assembly:X}, peFile=0x{data.PEAssembly:X}, isPEFile={data.IsPEFile}");
    }

    [Fact]
    public void GetModuleData_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetModuleData(0, out _);
        Assert.False(hr.Succeeded, "GetModuleData(0) should fail");
        Output?.WriteLine($"GetModuleData(0): hr={hr}");
    }

    [Fact]
    public void GetModuleData_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetModuleData(GarbageAddr, out _);
        Assert.False(hr.Succeeded, "GetModuleData(garbage) should fail");
        Output?.WriteLine($"GetModuleData(garbage): hr={hr}");
    }

    // ====================================================================
    // AssemblyModuleList
    // ====================================================================

    [Fact]
    public void GetAssemblyModuleList_Valid()
    {
        if (SkipIfUnavailable()) return;
        ulong assembly = GetFirstAssembly();
        if (assembly == 0) { Output?.WriteLine("No assembly found."); return; }

        ulong[] modules = new ulong[16];
        HResult hr = Fixture.SosDac.GetAssemblyModuleList(assembly, modules, out uint needed);
        Assert.True(hr.Succeeded, $"GetAssemblyModuleList failed: {hr}");
        Assert.True(needed > 0, "Expected at least one module per assembly");
        Output?.WriteLine($"Assembly 0x{assembly:X}: {needed} modules");
        for (uint i = 0; i < needed; i++)
            Output?.WriteLine($"  Module[{i}]=0x{modules[i]:X}");
    }

    [Fact]
    public void GetAssemblyModuleList_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;
        ulong[] modules = new ulong[16];
        HResult hr = Fixture.SosDac.GetAssemblyModuleList(0, modules, out _);
        Assert.False(hr.Succeeded, "GetAssemblyModuleList(0) should fail");
        Output?.WriteLine($"GetAssemblyModuleList(0): hr={hr}");
    }

    [Fact]
    public void GetAssemblyModuleList_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;
        ulong[] modules = new ulong[16];
        HResult hr = Fixture.SosDac.GetAssemblyModuleList(GarbageAddr, modules, out _);
        Assert.False(hr.Succeeded, "GetAssemblyModuleList(garbage) should fail");
        Output?.WriteLine($"GetAssemblyModuleList(garbage): hr={hr}");
    }

    // ====================================================================
    // GetILForModule
    // ====================================================================

    [Fact]
    public void GetILForModule_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetILForModule(0, 0, out _);
        Assert.False(hr.Succeeded, "GetILForModule(0,0) should fail");
        Output?.WriteLine($"GetILForModule(0,0): hr={hr}");
    }

    [Fact]
    public void GetILForModule_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetILForModule(GarbageAddr, 0x06000001, out _);
        Output?.WriteLine($"GetILForModule(garbage): hr={hr}");
    }

    [Fact]
    public void GetILForModule_ValidModuleGarbageRVA()
    {
        if (SkipIfUnavailable()) return;
        ulong moduleAddr = GetFirstModule();
        if (moduleAddr == 0) { Output?.WriteLine("No module found."); return; }

        // Use a bogus RVA
        HResult hr = Fixture.SosDac.GetILForModule(moduleAddr, 0xFFFFFFFF, out _);
        Output?.WriteLine($"GetILForModule(valid, bogusRVA): hr={hr}");
    }

    // ====================================================================
    // End-to-end walk: AppDomains → Assemblies → Modules → ModuleData
    // ====================================================================

    [Fact]
    public void WalkAppDomains_Assemblies_Modules()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetAppDomainStoreData(out var store);
        Assert.True(hr.Succeeded, $"GetAppDomainStoreData failed: {hr}");

        int totalAssemblies = 0;
        int totalModules = 0;

        // Walk each app domain
        ulong[] domains = new ulong[Math.Max(store.DomainCount, 1)];
        hr = Fixture.SosDac.GetAppDomainList(domains, out uint domainCount);
        Assert.True(hr.Succeeded, $"GetAppDomainList failed: {hr}");

        for (int d = 0; d < domainCount; d++)
        {
            ulong domain = domains[d];
            hr = Fixture.SosDac.GetAppDomainData(domain, out var domainData);
            Assert.True(hr.Succeeded, $"GetAppDomainData(0x{domain:X}) failed: {hr}");

            ulong[] assemblies = new ulong[Math.Max(domainData.AssemblyCount, 1)];
            hr = Fixture.SosDac.GetAssemblyList(domain, assemblies, out int asmCount);
            Assert.True(hr.Succeeded, $"GetAssemblyList failed: {hr}");
            totalAssemblies += asmCount;

            for (int a = 0; a < asmCount; a++)
            {
                ulong assembly = assemblies[a];
                hr = Fixture.SosDac.GetAssemblyData(domain, assembly, out var asmData);
                Assert.True(hr.Succeeded, $"GetAssemblyData(0x{assembly:X}) failed: {hr}");

                ulong[] modules = new ulong[Math.Max((int)asmData.ModuleCount, 1)];
                hr = Fixture.SosDac.GetAssemblyModuleList(assembly, modules, out uint modCount);
                Assert.True(hr.Succeeded, $"GetAssemblyModuleList failed: {hr}");
                totalModules += (int)modCount;

                for (uint m = 0; m < modCount; m++)
                {
                    hr = Fixture.SosDac.GetModuleData(modules[m], out var modData);
                    Assert.True(hr.Succeeded, $"GetModuleData(0x{modules[m]:X}) failed: {hr}");
                }
            }
        }

        Output?.WriteLine($"Walk complete: {domainCount} domains, {totalAssemblies} assemblies, {totalModules} modules");
        Assert.True(totalModules > 0, "Expected at least one module in the process");
    }

    // ====================================================================
    // Walk: SystemDomain assemblies + modules
    // ====================================================================

    [Fact]
    public void WalkSystemDomain_Assemblies_Modules()
    {
        if (SkipIfUnavailable()) return;
        var store = GetAppDomainStore();

        ulong[] assemblies = new ulong[128];
        HResult hr = Fixture.SosDac.GetAssemblyList(store.SystemDomain, assemblies, out int asmCount);
        if (!hr.Succeeded)
        {
            Output?.WriteLine($"GetAssemblyList(SystemDomain) returned {hr} — SystemDomain walk not supported on this build");
            return;
        }
        Output?.WriteLine($"SystemDomain has {asmCount} assemblies");

        for (int a = 0; a < asmCount; a++)
        {
            ulong assembly = assemblies[a];
            char[] nameBuf = new char[512];
            hr = Fixture.SosDac.GetAssemblyName(assembly, nameBuf, out uint nameNeeded);
            string name = hr.Succeeded && nameNeeded > 0
                ? new string(nameBuf, 0, (int)Math.Min(nameNeeded - 1, nameBuf.Length))
                : "<unnamed>";

            ulong[] modules = new ulong[16];
            hr = Fixture.SosDac.GetAssemblyModuleList(assembly, modules, out uint modCount);
            Assert.True(hr.Succeeded, $"GetAssemblyModuleList(0x{assembly:X}) failed: {hr}");

            Output?.WriteLine($"  Assembly '{name}': {modCount} modules");

            for (uint m = 0; m < modCount; m++)
            {
                hr = Fixture.SosDac.GetModuleData(modules[m], out var modData);
                Assert.True(hr.Succeeded, $"GetModuleData(0x{modules[m]:X}) failed: {hr}");
                Output?.WriteLine($"    Module 0x{modules[m]:X}: peFile=0x{modData.PEAssembly:X}");
            }
        }
    }
}
