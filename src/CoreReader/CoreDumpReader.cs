using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace CoreReader;

/// <summary>
/// Information about a single thread from an NT_PRSTATUS note.
/// </summary>
public sealed class ThreadInfo
{
    public uint ThreadId { get; }
    public uint ProcessId { get; }
    public int Signal { get; }
    public ElfRegSetX64 Registers { get; }

    internal ThreadInfo(in ElfPrStatusX64 prstatus)
    {
        ThreadId = prstatus.Pid;
        ProcessId = prstatus.PGrp;
        Signal = prstatus.CurrentSignal;
        Registers = prstatus.Registers;
    }
}

/// <summary>
/// A single memory-mapped file region from an NT_FILE note.
/// </summary>
public sealed class MappedFile
{
    public string FilePath { get; }
    public ulong Start { get; }
    public ulong End { get; }
    public ulong PageOffset { get; }

    internal MappedFile(string filePath, ulong start, ulong end, ulong pageOffset)
    {
        FilePath = filePath;
        Start = start;
        End = end;
        PageOffset = pageOffset;
    }
}

/// <summary>
/// Parses PT_NOTE segments from an ELF core dump to extract thread info,
/// auxiliary vector, and mapped file information.
/// </summary>
public sealed class CoreDumpReader
{
    private readonly ElfReader _elf;
    private readonly List<ThreadInfo> _threads;
    private readonly Dictionary<ulong, ulong> _auxVector;
    private readonly List<MappedFile> _mappedFiles;

    /// <summary>Threads found in the core dump (from NT_PRSTATUS notes).</summary>
    public IReadOnlyList<ThreadInfo> Threads => _threads;

    /// <summary>Auxiliary vector entries (from NT_AUXV note).</summary>
    public IReadOnlyDictionary<ulong, ulong> AuxVector => _auxVector;

    /// <summary>Memory-mapped file regions (from NT_FILE note).</summary>
    public IReadOnlyList<MappedFile> MappedFiles => _mappedFiles;

    /// <summary>The underlying ELF reader.</summary>
    public ElfReader Elf => _elf;

    /// <summary>
    /// Process ID (from the first thread's prstatus PGrp field).
    /// Returns 0 if no threads were found.
    /// </summary>
    public uint ProcessId => _threads.Count > 0 ? _threads[0].ProcessId : 0;

    /// <summary>
    /// Creates a CoreDumpReader by parsing all PT_NOTE segments in the given ELF reader.
    /// </summary>
    /// <param name="elf">An already-opened ElfReader for a core dump file.</param>
    /// <exception cref="ArgumentException">The ELF file is not a core dump.</exception>
    public CoreDumpReader(ElfReader elf)
    {
        ArgumentNullException.ThrowIfNull(elf);
        if (!elf.IsCoreDump)
            throw new ArgumentException("ELF file is not a core dump.", nameof(elf));

        _elf = elf;
        _threads = [];
        _auxVector = [];
        _mappedFiles = [];

        ParseNoteSegments();
    }

    private void ParseNoteSegments()
    {
        int noteHeaderSize = Unsafe.SizeOf<ElfNoteHeader>();

        foreach (var segment in _elf.GetNoteSegments())
        {
            long segmentEnd = (long)(segment.FileOffset + segment.FileSize);
            long position = (long)segment.FileOffset;

            while (position + noteHeaderSize <= segmentEnd)
            {
                var header = _elf.Read<ElfNoteHeader>(position);

                long nameStart = position + noteHeaderSize;
                long nameAligned = Align4(header.NameSize);
                long descStart = nameStart + nameAligned;
                long descAligned = Align4(header.DescSize);
                long nextNote = descStart + descAligned;

                // Sanity check: don't read past the segment
                if (nextNote > segmentEnd || header.NameSize > 256 || header.DescSize > 100 * 1024 * 1024)
                    break;

                // Read the note name (typically "CORE\0" or "LINUX\0")
                string noteName = ReadNoteName(nameStart, header.NameSize);

                if (noteName is "CORE" or "LINUX")
                {
                    switch (header.Type)
                    {
                        case ElfNoteType.PrStatus:
                            ParsePrStatus(descStart, header.DescSize);
                            break;

                        case ElfNoteType.Auxv:
                            ParseAuxVector(descStart, header.DescSize);
                            break;

                        case ElfNoteType.File:
                            ParseFileTable(descStart, header.DescSize);
                            break;
                    }
                }

                position = nextNote;
            }
        }
    }

    private string ReadNoteName(long offset, uint size)
    {
        if (size == 0)
            return string.Empty;

        Span<byte> buf = stackalloc byte[(int)Math.Min(size, 256)];
        int read = _elf.ReadBytes(offset, buf);
        if (read == 0)
            return string.Empty;

        // Trim trailing null
        int len = buf[..read].IndexOf((byte)0);
        if (len < 0) len = read;

        return Encoding.ASCII.GetString(buf[..len]);
    }

    private void ParsePrStatus(long descOffset, uint descSize)
    {
        int expectedSize = Unsafe.SizeOf<ElfPrStatusX64>();
        if (descSize < expectedSize)
            return;

        var prstatus = _elf.Read<ElfPrStatusX64>(descOffset);
        _threads.Add(new ThreadInfo(in prstatus));
    }

    private void ParseAuxVector(long descOffset, uint descSize)
    {
        int entrySize = Unsafe.SizeOf<ElfAuxv64>();
        if (descSize < (uint)entrySize)
            return;

        long position = descOffset;
        long end = descOffset + descSize;

        while (position + entrySize <= end)
        {
            var entry = _elf.Read<ElfAuxv64>(position);
            if (entry.Type == (ulong)ElfAuxvType.Null)
                break;

            _auxVector[entry.Type] = entry.Value;
            position += entrySize;
        }
    }

    private void ParseFileTable(long descOffset, uint descSize)
    {
        int headerSize = Unsafe.SizeOf<ElfFileTableHeader64>();
        int entrySize = Unsafe.SizeOf<ElfFileTableEntry64>();

        if (descSize < (uint)headerSize)
            return;

        var fileHeader = _elf.Read<ElfFileTableHeader64>(descOffset);
        long count = (long)fileHeader.EntryCount;

        if (count <= 0 || count > 100_000)
            return;

        long entriesStart = descOffset + headerSize;
        long entriesEnd = entriesStart + count * entrySize;
        long stringsStart = entriesEnd;

        // Verify we have enough data for all entries
        if (entriesEnd - descOffset > descSize)
            return;

        // Read all entry pointers first
        var entries = new ElfFileTableEntry64[count];
        for (int i = 0; i < count; i++)
            entries[i] = _elf.Read<ElfFileTableEntry64>(entriesStart + i * entrySize);

        // Read the filename strings that follow the entries.
        // They are null-terminated, packed sequentially.
        long stringsSize = descOffset + descSize - stringsStart;
        if (stringsSize <= 0)
            return;

        byte[] stringData = new byte[stringsSize];
        _elf.ReadBytes(stringsStart, stringData);

        int strPos = 0;
        for (int i = 0; i < count; i++)
        {
            // Find the null terminator for this filename
            int nullIdx = Array.IndexOf<byte>(stringData, 0, strPos);
            if (nullIdx < 0)
                break;

            string filePath = Encoding.UTF8.GetString(stringData, strPos, nullIdx - strPos);
            _mappedFiles.Add(new MappedFile(filePath, entries[i].Start, entries[i].Stop, entries[i].PageOffset));
            strPos = nullIdx + 1;
        }
    }

    private static long Align4(uint value) => (value + 3) & ~3L;
}
