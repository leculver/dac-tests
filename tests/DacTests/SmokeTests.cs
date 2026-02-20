using DacInterop;
using Xunit;
using Xunit.Abstractions;

namespace DacTests;

/// <summary>
/// End-to-end smoke tests validating the entire infrastructure stack:
/// ELF reader → CoreDumpReader → MemoryReader → DataTarget → DacLoader → DAC calls.
///
/// When no coredump/DAC is available, tests pass trivially with a skip message.
/// When infrastructure IS available, they exercise real validation.
/// </summary>
public class SmokeTests : DacTestBase
{
    public SmokeTests(DacTestFixture fixture, ITestOutputHelper output)
        : base(fixture, output) { }

    [Fact]
    public void DacLoads()
    {
        if (SkipIfUnavailable()) return;
        Assert.True(Fixture.Available, "Fixture should be available when skip didn't fire");
        Output?.WriteLine("DAC loaded successfully.");
    }

    [Fact]
    public void ElfReaderParsesHeaders()
    {
        if (SkipIfUnavailable()) return;
        var elf = Fixture.Elf;
        Assert.True(elf.ProgramHeaders.Count > 0, "ELF should have program headers");
        Output?.WriteLine($"ELF has {elf.ProgramHeaders.Count} program headers.");
    }

    [Fact]
    public void CoreDumpHasThreads()
    {
        if (SkipIfUnavailable()) return;
        var core = Fixture.CoreDump;
        Assert.True(core.Threads.Count > 0, "Core dump should have at least one thread");
        Output?.WriteLine($"Core dump has {core.Threads.Count} threads.");
        foreach (var t in core.Threads)
            Output?.WriteLine($"  Thread {t.ThreadId} (signal {t.Signal})");
    }

    [Fact]
    public void CoreDumpHasMappedFiles()
    {
        if (SkipIfUnavailable()) return;
        var core = Fixture.CoreDump;
        Assert.True(core.MappedFiles.Count > 0, "Core dump should have mapped files");
        bool hasCoreCLR = false;
        foreach (var f in core.MappedFiles)
        {
            if (f.FilePath.Contains("libcoreclr", StringComparison.OrdinalIgnoreCase))
                hasCoreCLR = true;
        }
        Output?.WriteLine($"Core dump has {core.MappedFiles.Count} mapped files, coreclr found: {hasCoreCLR}");
    }

    [Fact]
    public void MemoryReaderCanRead()
    {
        if (SkipIfUnavailable()) return;
        var mem = Fixture.Memory;
        var loadSegment = Fixture.Elf.ProgramHeaders
            .FirstOrDefault(p => p.Type == CoreReader.ElfProgramHeaderType.Load && p.FileSize > 0);
        Assert.NotNull(loadSegment);

        byte[] buf = new byte[4];
        int bytesRead = mem.ReadMemory(loadSegment.VirtualAddress, buf);
        Assert.True(bytesRead > 0, "Should be able to read from a LOAD segment");
        Output?.WriteLine($"Read {bytesRead} bytes from VA 0x{loadSegment.VirtualAddress:X}");
    }

    [Fact]
    public void SosDacInterfaceObtained()
    {
        if (SkipIfUnavailable()) return;
        Assert.NotNull(Fixture.SosDac);
        Output?.WriteLine("ISOSDacInterface obtained via QueryInterface.");
    }

    [Fact]
    public void GetThreadStoreDataSucceeds()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetThreadStoreData(out var data);
        Assert.True(hr.Succeeded, $"GetThreadStoreData failed: {hr}");
        Assert.True(data.ThreadCount > 0, "Should have at least one managed thread");
        Output?.WriteLine($"ThreadStore: {data.ThreadCount} threads, first=0x{data.FirstThread:X}");
    }

    [Fact]
    public void GetAppDomainStoreDataSucceeds()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetAppDomainStoreData(out var data);
        Assert.True(hr.Succeeded, $"GetAppDomainStoreData failed: {hr}");
        Output?.WriteLine($"AppDomainStore: domainCount={data.DomainCount}, shared=0x{data.SharedDomain:X}, system=0x{data.SystemDomain:X}");
    }

    [Fact]
    public void CanWalkThreads()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetThreadStoreData(out var store);
        Assert.True(hr.Succeeded, $"GetThreadStoreData failed: {hr}");

        ulong threadAddr = store.FirstThread;
        int count = 0;
        while (threadAddr != 0 && count < store.ThreadCount + 1)
        {
            hr = Fixture.SosDac.GetThreadData(threadAddr, out var threadData);
            Assert.True(hr.Succeeded, $"GetThreadData(0x{threadAddr:X}) failed: {hr}");
            Output?.WriteLine($"  Thread 0x{threadAddr:X}: osId={threadData.OsThreadId}, next=0x{threadData.NextThread:X}");
            threadAddr = threadData.NextThread;
            count++;
        }
        Assert.Equal(store.ThreadCount, count);
        Output?.WriteLine($"Walked {count} threads successfully.");
    }

    [Fact]
    public void CanEnumerateAppDomains()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetAppDomainStoreData(out var store);
        Assert.True(hr.Succeeded, $"GetAppDomainStoreData failed: {hr}");

        if (store.DomainCount > 0)
        {
            ulong[] domains = new ulong[store.DomainCount];
            hr = Fixture.SosDac.GetAppDomainList(domains, out uint needed);
            Assert.True(hr.Succeeded, $"GetAppDomainList failed: {hr}");

            for (int i = 0; i < needed; i++)
            {
                hr = Fixture.SosDac.GetAppDomainData(domains[i], out var domainData);
                Assert.True(hr.Succeeded, $"GetAppDomainData(0x{domains[i]:X}) failed: {hr}");

                char[] nameBuf = new char[256];
                hr = Fixture.SosDac.GetAppDomainName(domains[i], nameBuf, out uint nameNeeded);
                string name = hr.Succeeded && nameNeeded > 0
                    ? new string(nameBuf, 0, (int)Math.Min(nameNeeded - 1, nameBuf.Length))
                    : "<unnamed>";
                Output?.WriteLine($"  AppDomain 0x{domains[i]:X}: '{name}', assemblies={domainData.AssemblyCount}");
            }
        }
        Output?.WriteLine($"Enumerated {store.DomainCount} app domains.");
    }

    [Fact]
    public void ProcessFlushDoesNotCrash()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.Process.Flush();
        Assert.True(hr.Succeeded, $"IXCLRDataProcess::Flush failed: {hr}");
        Output?.WriteLine("IXCLRDataProcess::Flush succeeded.");
    }
}
