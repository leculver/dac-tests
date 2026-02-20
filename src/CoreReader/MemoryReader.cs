namespace CoreReader;

/// <summary>
/// Represents a contiguous range of virtual memory backed by file data.
/// </summary>
public readonly struct MemoryRange
{
    public ulong VirtualAddress { get; }
    public ulong VirtualSize { get; }
    public ulong FileOffset { get; }
    public ulong FileSize { get; }
    public bool IsReadable { get; }
    public bool IsWritable { get; }
    public bool IsExecutable { get; }

    internal MemoryRange(ElfProgramSegment segment)
    {
        VirtualAddress = segment.VirtualAddress;
        VirtualSize = segment.VirtualSize;
        FileOffset = segment.FileOffset;
        FileSize = segment.FileSize;
        IsReadable = segment.IsReadable;
        IsWritable = segment.IsWritable;
        IsExecutable = segment.IsExecutable;
    }
}

/// <summary>
/// Maps virtual addresses to file offsets using PT_LOAD segments from an ELF core dump.
/// Thread-safe — delegates all I/O to ElfReader which holds a lock.
/// </summary>
public sealed class MemoryReader
{
    private readonly ElfReader _elf;
    private readonly MemoryRange[] _segments; // sorted by VirtualAddress

    /// <summary>All memory ranges backed by file data, sorted by virtual address.</summary>
    public IReadOnlyList<MemoryRange> MemoryRanges => _segments;

    /// <summary>
    /// Creates a MemoryReader from an ElfReader. Extracts and sorts PT_LOAD segments
    /// that have file-backed data (FileSize > 0).
    /// </summary>
    public MemoryReader(ElfReader elf)
    {
        ArgumentNullException.ThrowIfNull(elf);
        _elf = elf;

        _segments = elf.GetLoadSegments()
            .Where(s => s.FileSize > 0)
            .Select(s => new MemoryRange(s))
            .ToArray();
    }

    /// <summary>
    /// Reads memory at the given virtual address into the buffer.
    /// Returns the number of bytes actually read. Reads may span multiple
    /// contiguous PT_LOAD segments.
    /// </summary>
    /// <param name="address">Virtual address to read from.</param>
    /// <param name="buffer">Destination buffer.</param>
    /// <returns>Number of bytes read. 0 if the address is not mapped.</returns>
    public int ReadMemory(ulong address, Span<byte> buffer)
    {
        if (address == 0 || buffer.Length == 0 || _segments.Length == 0)
            return 0;

        int i = FindSegment(address);
        if (i < 0)
            return 0;

        int bytesRead = 0;
        for (; i < _segments.Length && bytesRead < buffer.Length; i++)
        {
            ref readonly MemoryRange seg = ref _segments[i];

            if (seg.VirtualAddress > address)
                break;

            if (address >= seg.VirtualAddress + seg.VirtualSize)
                continue;

            ulong offsetInSegment = address - seg.VirtualAddress;

            // Limit read to file-backed portion of the segment
            if (offsetInSegment >= seg.FileSize)
                break;

            ulong availableInFile = seg.FileSize - offsetInSegment;
            int toRead = (int)Math.Min((ulong)(buffer.Length - bytesRead), availableInFile);

            long fileOffset = (long)(seg.FileOffset + offsetInSegment);
            int read = _elf.ReadBytes(fileOffset, buffer.Slice(bytesRead, toRead));
            if (read < toRead)
                break;

            bytesRead += read;
            address += (ulong)read;
        }

        return bytesRead;
    }

    /// <summary>
    /// Returns the memory ranges visible at the given virtual address.
    /// </summary>
    public IEnumerable<MemoryRange> GetMemoryRanges() => _segments;

    /// <summary>
    /// Checks whether the given virtual address falls within a mapped PT_LOAD segment.
    /// </summary>
    public bool IsAddressMapped(ulong address)
    {
        return FindSegment(address) >= 0;
    }

    /// <summary>
    /// Binary search for the first segment containing the given address.
    /// Returns the index into _segments or -1 if not found.
    /// </summary>
    private int FindSegment(ulong address)
    {
        int lower = 0;
        int upper = _segments.Length - 1;

        while (lower <= upper)
        {
            int mid = (lower + upper) >> 1;
            ref readonly MemoryRange seg = ref _segments[mid];

            if (seg.VirtualAddress <= address && address < seg.VirtualAddress + seg.VirtualSize)
            {
                // Walk back in case overlapping/adjacent segments exist
                while (mid > 0 && address < _segments[mid - 1].VirtualAddress + _segments[mid - 1].VirtualSize)
                    mid--;

                return mid;
            }

            if (address < seg.VirtualAddress)
                upper = mid - 1;
            else
                lower = mid + 1;
        }

        return -1;
    }
}
