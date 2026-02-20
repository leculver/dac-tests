using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using CoreReader;
using Xunit;

namespace DacTests;

/// <summary>
/// Tests for MemoryReader: virtual address → file offset mapping via PT_LOAD segments.
/// Uses synthetic ELF core dump files with PT_LOAD segments containing known data.
/// </summary>
public class MemoryReaderTests : IDisposable
{
    private readonly List<string> _tempFiles = [];

    public void Dispose()
    {
        foreach (var f in _tempFiles)
        {
            try { File.Delete(f); } catch { }
        }
    }

    private string WriteTempElf(byte[] data)
    {
        string path = Path.Combine(Path.GetTempPath(), $"memtest_{Guid.NewGuid():N}.bin");
        File.WriteAllBytes(path, data);
        _tempFiles.Add(path);
        return path;
    }

    private static void WriteStruct<T>(byte[] dest, int offset, T value) where T : unmanaged
    {
        MemoryMarshal.Write(dest.AsSpan(offset), in value);
    }

    /// <summary>
    /// Builds an ELF core file with specified PT_LOAD segments and data regions.
    /// Each LoadRegion specifies the segment metadata and the actual data to place at its file offset.
    /// </summary>
    private byte[] BuildCoreWithLoads(params LoadRegion[] regions)
    {
        int headerSize = Unsafe.SizeOf<Elf64Header>();
        int phEntrySize = Unsafe.SizeOf<Elf64ProgramHeader>();
        int phCount = regions.Length;

        long phOffset = headerSize;
        long dataStart = phOffset + phCount * phEntrySize;

        // Assign file offsets to each region and calculate total size
        long currentOffset = dataStart;
        var phdrs = new Elf64ProgramHeader[phCount];
        for (int i = 0; i < regions.Length; i++)
        {
            phdrs[i] = new Elf64ProgramHeader
            {
                Type = ElfProgramHeaderType.Load,
                Flags = regions[i].Flags,
                FileOffset = (ulong)currentOffset,
                VirtualAddress = regions[i].VirtualAddress,
                PhysicalAddress = regions[i].VirtualAddress,
                FileSize = (ulong)regions[i].Data.Length,
                VirtualSize = regions[i].VirtualSize > 0
                    ? regions[i].VirtualSize
                    : (ulong)regions[i].Data.Length,
                Alignment = 0x1000,
            };
            currentOffset += regions[i].Data.Length;
        }

        long totalSize = currentOffset;
        byte[] data = new byte[totalSize];

        // Write ELF header
        WriteStruct(data, 0, new Elf64Header_Writable
        {
            Magic = Elf64Header.ElfMagic,
            Class = ElfClass.Class64,
            Data = ElfData.LittleEndian,
            Version = 1,
            Type = ElfType.Core,
            Machine = ElfMachine.EM_X86_64,
            ElfVersion = 1,
            ProgramHeaderOffset = (ulong)phOffset,
            HeaderSize = (ushort)headerSize,
            ProgramHeaderEntrySize = (ushort)phEntrySize,
            ProgramHeaderCount = (ushort)phCount,
        });

        // Write program headers
        for (int i = 0; i < phCount; i++)
            WriteStruct(data, (int)phOffset + i * phEntrySize, phdrs[i]);

        // Write segment data
        for (int i = 0; i < regions.Length; i++)
            Array.Copy(regions[i].Data, 0, data, (long)phdrs[i].FileOffset, regions[i].Data.Length);

        return data;
    }

    [Fact]
    public void ReadMemory_SingleSegment_ReadsCorrectData()
    {
        byte[] payload = [0xDE, 0xAD, 0xBE, 0xEF, 0xCA, 0xFE, 0xBA, 0xBE];
        byte[] elf = BuildCoreWithLoads(new LoadRegion(0x400000, payload));
        string path = WriteTempElf(elf);

        using var elfReader = ElfReader.Open(path);
        var mem = new MemoryReader(elfReader);

        byte[] buf = new byte[8];
        int read = mem.ReadMemory(0x400000, buf);

        Assert.Equal(8, read);
        Assert.Equal(payload, buf);
    }

    [Fact]
    public void ReadMemory_OffsetWithinSegment()
    {
        byte[] payload = [0x00, 0x11, 0x22, 0x33, 0x44, 0x55, 0x66, 0x77];
        byte[] elf = BuildCoreWithLoads(new LoadRegion(0x400000, payload));
        string path = WriteTempElf(elf);

        using var elfReader = ElfReader.Open(path);
        var mem = new MemoryReader(elfReader);

        byte[] buf = new byte[4];
        int read = mem.ReadMemory(0x400004, buf);

        Assert.Equal(4, read);
        Assert.Equal([0x44, 0x55, 0x66, 0x77], buf);
    }

    [Fact]
    public void ReadMemory_PastEndOfFileSize_Truncated()
    {
        byte[] payload = [0xAA, 0xBB, 0xCC];
        byte[] elf = BuildCoreWithLoads(new LoadRegion(0x400000, payload));
        string path = WriteTempElf(elf);

        using var elfReader = ElfReader.Open(path);
        var mem = new MemoryReader(elfReader);

        byte[] buf = new byte[8];
        int read = mem.ReadMemory(0x400000, buf);

        Assert.Equal(3, read);
        Assert.Equal(0xAA, buf[0]);
        Assert.Equal(0xBB, buf[1]);
        Assert.Equal(0xCC, buf[2]);
    }

    [Fact]
    public void ReadMemory_UnmappedAddress_ReturnsZero()
    {
        byte[] payload = [0x01, 0x02];
        byte[] elf = BuildCoreWithLoads(new LoadRegion(0x400000, payload));
        string path = WriteTempElf(elf);

        using var elfReader = ElfReader.Open(path);
        var mem = new MemoryReader(elfReader);

        byte[] buf = new byte[4];
        int read = mem.ReadMemory(0x600000, buf);

        Assert.Equal(0, read);
    }

    [Fact]
    public void ReadMemory_AddressZero_ReturnsZero()
    {
        byte[] payload = [0x01];
        byte[] elf = BuildCoreWithLoads(new LoadRegion(0x400000, payload));
        string path = WriteTempElf(elf);

        using var elfReader = ElfReader.Open(path);
        var mem = new MemoryReader(elfReader);

        byte[] buf = new byte[4];
        int read = mem.ReadMemory(0, buf);

        Assert.Equal(0, read);
    }

    [Fact]
    public void ReadMemory_EmptyBuffer_ReturnsZero()
    {
        byte[] payload = [0x01, 0x02];
        byte[] elf = BuildCoreWithLoads(new LoadRegion(0x400000, payload));
        string path = WriteTempElf(elf);

        using var elfReader = ElfReader.Open(path);
        var mem = new MemoryReader(elfReader);

        int read = mem.ReadMemory(0x400000, Span<byte>.Empty);

        Assert.Equal(0, read);
    }

    [Fact]
    public void ReadMemory_MultipleSegments_ReadsFromCorrectOne()
    {
        byte[] dataLow = [0xAA, 0xBB, 0xCC, 0xDD];
        byte[] dataHigh = [0x11, 0x22, 0x33, 0x44];
        byte[] elf = BuildCoreWithLoads(
            new LoadRegion(0x400000, dataLow),
            new LoadRegion(0x800000, dataHigh));
        string path = WriteTempElf(elf);

        using var elfReader = ElfReader.Open(path);
        var mem = new MemoryReader(elfReader);

        byte[] buf1 = new byte[4];
        int read1 = mem.ReadMemory(0x400000, buf1);
        Assert.Equal(4, read1);
        Assert.Equal(dataLow, buf1);

        byte[] buf2 = new byte[4];
        int read2 = mem.ReadMemory(0x800000, buf2);
        Assert.Equal(4, read2);
        Assert.Equal(dataHigh, buf2);
    }

    [Fact]
    public void ReadMemory_BetweenSegments_ReturnsZero()
    {
        byte[] elf = BuildCoreWithLoads(
            new LoadRegion(0x400000, [0x01, 0x02]),
            new LoadRegion(0x800000, [0x03, 0x04]));
        string path = WriteTempElf(elf);

        using var elfReader = ElfReader.Open(path);
        var mem = new MemoryReader(elfReader);

        byte[] buf = new byte[4];
        int read = mem.ReadMemory(0x600000, buf);

        Assert.Equal(0, read);
    }

    [Fact]
    public void ReadMemory_VirtualSizeLargerThanFileSize_DoesNotReadBeyondFileData()
    {
        // Segment has 4 bytes of file data but 0x1000 virtual size (BSS-like)
        byte[] payload = [0xDE, 0xAD, 0xBE, 0xEF];
        byte[] elf = BuildCoreWithLoads(
            new LoadRegion(0x400000, payload, virtualSize: 0x1000));
        string path = WriteTempElf(elf);

        using var elfReader = ElfReader.Open(path);
        var mem = new MemoryReader(elfReader);

        // Reading within file-backed portion works
        byte[] buf1 = new byte[4];
        int read1 = mem.ReadMemory(0x400000, buf1);
        Assert.Equal(4, read1);
        Assert.Equal(payload, buf1);

        // Reading at offset beyond file data returns 0
        byte[] buf2 = new byte[4];
        int read2 = mem.ReadMemory(0x400004, buf2);
        Assert.Equal(0, read2);
    }

    [Fact]
    public void GetMemoryRanges_ReturnsAllLoadSegments()
    {
        byte[] elf = BuildCoreWithLoads(
            new LoadRegion(0x400000, [0x01], flags: ElfProgramHeaderFlags.Readable | ElfProgramHeaderFlags.Executable),
            new LoadRegion(0x800000, [0x02], flags: ElfProgramHeaderFlags.Readable | ElfProgramHeaderFlags.Writable));
        string path = WriteTempElf(elf);

        using var elfReader = ElfReader.Open(path);
        var mem = new MemoryReader(elfReader);

        var ranges = mem.GetMemoryRanges().ToList();
        Assert.Equal(2, ranges.Count);

        Assert.Equal(0x400000UL, ranges[0].VirtualAddress);
        Assert.True(ranges[0].IsReadable);
        Assert.True(ranges[0].IsExecutable);
        Assert.False(ranges[0].IsWritable);

        Assert.Equal(0x800000UL, ranges[1].VirtualAddress);
        Assert.True(ranges[1].IsReadable);
        Assert.True(ranges[1].IsWritable);
        Assert.False(ranges[1].IsExecutable);
    }

    [Fact]
    public void IsAddressMapped_ReturnsTrueForMappedAddress()
    {
        byte[] elf = BuildCoreWithLoads(new LoadRegion(0x400000, new byte[0x100]));
        string path = WriteTempElf(elf);

        using var elfReader = ElfReader.Open(path);
        var mem = new MemoryReader(elfReader);

        Assert.True(mem.IsAddressMapped(0x400000));
        Assert.True(mem.IsAddressMapped(0x400080));
        Assert.False(mem.IsAddressMapped(0x500000));
        Assert.False(mem.IsAddressMapped(0));
    }

    [Fact]
    public void NoSegments_ReadReturnsZero()
    {
        // Build an ELF with no program headers at all
        int headerSize = Unsafe.SizeOf<Elf64Header>();
        byte[] data = new byte[headerSize];
        WriteStruct(data, 0, new Elf64Header_Writable
        {
            Magic = Elf64Header.ElfMagic,
            Class = ElfClass.Class64,
            Data = ElfData.LittleEndian,
            Version = 1,
            Type = ElfType.Core,
            Machine = ElfMachine.EM_X86_64,
            ElfVersion = 1,
            HeaderSize = (ushort)headerSize,
        });
        string path = WriteTempElf(data);

        using var elfReader = ElfReader.Open(path);
        var mem = new MemoryReader(elfReader);

        byte[] buf = new byte[4];
        int read = mem.ReadMemory(0x400000, buf);
        Assert.Equal(0, read);
        Assert.Empty(mem.MemoryRanges);
    }

    [Fact]
    public void ReadMemory_ManySegments_BinarySearchWorks()
    {
        // Create 16 segments to exercise binary search
        var regions = new LoadRegion[16];
        for (int i = 0; i < 16; i++)
        {
            ulong vaddr = (ulong)(0x400000 + i * 0x10000);
            byte[] payload = [(byte)(i + 1)];
            regions[i] = new LoadRegion(vaddr, payload);
        }

        byte[] elf = BuildCoreWithLoads(regions);
        string path = WriteTempElf(elf);

        using var elfReader = ElfReader.Open(path);
        var mem = new MemoryReader(elfReader);

        // Read from first, middle, and last segments
        byte[] buf = new byte[1];

        mem.ReadMemory(0x400000, buf);
        Assert.Equal(1, buf[0]);

        mem.ReadMemory(0x400000 + 8 * 0x10000, buf);
        Assert.Equal(9, buf[0]);

        mem.ReadMemory(0x400000 + 15 * 0x10000, buf);
        Assert.Equal(16, buf[0]);
    }

    [Fact]
    public void ReadMemory_ThreadSafety_ConcurrentReads()
    {
        byte[] payload = new byte[256];
        for (int i = 0; i < 256; i++)
            payload[i] = (byte)i;

        byte[] elf = BuildCoreWithLoads(new LoadRegion(0x400000, payload));
        string path = WriteTempElf(elf);

        using var elfReader = ElfReader.Open(path);
        var mem = new MemoryReader(elfReader);

        Parallel.For(0, 100, _ =>
        {
            byte[] buf = new byte[256];
            int read = mem.ReadMemory(0x400000, buf);
            Assert.Equal(256, read);
            for (int j = 0; j < 256; j++)
                Assert.Equal((byte)j, buf[j]);
        });
    }

    [Fact]
    public void MemoryRanges_SortedByVirtualAddress()
    {
        // Deliberately add regions out of order — GetLoadSegments sorts them
        byte[] elf = BuildCoreWithLoads(
            new LoadRegion(0xC00000, [0x03]),
            new LoadRegion(0x400000, [0x01]),
            new LoadRegion(0x800000, [0x02]));
        string path = WriteTempElf(elf);

        using var elfReader = ElfReader.Open(path);
        var mem = new MemoryReader(elfReader);

        var ranges = mem.MemoryRanges;
        Assert.Equal(3, ranges.Count);
        Assert.True(ranges[0].VirtualAddress < ranges[1].VirtualAddress);
        Assert.True(ranges[1].VirtualAddress < ranges[2].VirtualAddress);
    }

    /// <summary>Helper to define a PT_LOAD region with its data.</summary>
    private readonly struct LoadRegion
    {
        public ulong VirtualAddress { get; }
        public byte[] Data { get; }
        public ulong VirtualSize { get; }
        public ElfProgramHeaderFlags Flags { get; }

        public LoadRegion(ulong virtualAddress, byte[] data,
            ulong virtualSize = 0,
            ElfProgramHeaderFlags flags = ElfProgramHeaderFlags.Readable)
        {
            VirtualAddress = virtualAddress;
            Data = data;
            VirtualSize = virtualSize;
            Flags = flags;
        }
    }

    [StructLayout(LayoutKind.Sequential, Pack = 1)]
    private struct Elf64Header_Writable
    {
        public uint Magic;
        public ElfClass Class;
        public ElfData Data;
        public byte Version;
        public byte OsAbi;
        public ulong Padding;
        public ElfType Type;
        public ElfMachine Machine;
        public uint ElfVersion;
        public ulong EntryPoint;
        public ulong ProgramHeaderOffset;
        public ulong SectionHeaderOffset;
        public uint Flags;
        public ushort HeaderSize;
        public ushort ProgramHeaderEntrySize;
        public ushort ProgramHeaderCount;
        public ushort SectionHeaderEntrySize;
        public ushort SectionHeaderCount;
        public ushort SectionHeaderStringIndex;
    }
}
