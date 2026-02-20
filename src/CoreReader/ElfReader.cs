using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace CoreReader;

/// <summary>
/// Parsed program header with convenience properties.
/// </summary>
public sealed class ElfProgramSegment
{
    public ElfProgramHeaderType Type { get; }
    public ElfProgramHeaderFlags Flags { get; }
    public ulong FileOffset { get; }
    public ulong VirtualAddress { get; }
    public ulong PhysicalAddress { get; }
    public ulong FileSize { get; }
    public ulong VirtualSize { get; }
    public ulong Alignment { get; }

    public bool IsReadable => (Flags & ElfProgramHeaderFlags.Readable) != 0;
    public bool IsWritable => (Flags & ElfProgramHeaderFlags.Writable) != 0;
    public bool IsExecutable => (Flags & ElfProgramHeaderFlags.Executable) != 0;

    internal ElfProgramSegment(in Elf64ProgramHeader raw)
    {
        Type = raw.Type;
        Flags = raw.Flags;
        FileOffset = raw.FileOffset;
        VirtualAddress = raw.VirtualAddress;
        PhysicalAddress = raw.PhysicalAddress;
        FileSize = raw.FileSize;
        VirtualSize = raw.VirtualSize;
        Alignment = raw.Alignment;
    }
}

/// <summary>
/// Parsed section header with convenience properties.
/// </summary>
public sealed class ElfSection
{
    public uint NameIndex { get; }
    public string Name { get; internal set; }
    public ElfSectionHeaderType Type { get; }
    public ulong Flags { get; }
    public ulong VirtualAddress { get; }
    public ulong FileOffset { get; }
    public ulong FileSize { get; }
    public uint Link { get; }
    public uint Info { get; }
    public ulong Alignment { get; }
    public ulong EntrySize { get; }

    internal ElfSection(in Elf64SectionHeader raw)
    {
        NameIndex = raw.NameIndex;
        Name = string.Empty;
        Type = raw.Type;
        Flags = raw.Flags;
        VirtualAddress = raw.VirtualAddress;
        FileOffset = raw.FileOffset;
        FileSize = raw.FileSize;
        Link = raw.Link;
        Info = raw.Info;
        Alignment = raw.Alignment;
        EntrySize = raw.EntrySize;
    }
}

/// <summary>
/// Thread-safe reader for 64-bit ELF files. Parses the ELF header, program headers,
/// and section headers. Designed for reading Linux coredumps.
/// </summary>
public sealed class ElfReader : IDisposable
{
    private readonly FileStream _stream;
    private readonly object _lock = new();
    private bool _disposed;

    /// <summary>The parsed ELF file header.</summary>
    public Elf64Header Header { get; }

    /// <summary>Program headers (segments).</summary>
    public IReadOnlyList<ElfProgramSegment> ProgramHeaders { get; }

    /// <summary>Section headers.</summary>
    public IReadOnlyList<ElfSection> SectionHeaders { get; }

    /// <summary>Whether this is a core dump file.</summary>
    public bool IsCoreDump => Header.Type == ElfType.Core;

    /// <summary>The machine architecture.</summary>
    public ElfMachine Machine => Header.Machine;

    /// <summary>The path to the ELF file.</summary>
    public string FilePath { get; }

    /// <summary>The length of the underlying file in bytes.</summary>
    public long FileLength { get; }

    private ElfReader(string path, FileStream stream, Elf64Header header,
        List<ElfProgramSegment> programHeaders, List<ElfSection> sectionHeaders)
    {
        FilePath = path;
        _stream = stream;
        Header = header;
        FileLength = stream.Length;
        ProgramHeaders = programHeaders.AsReadOnly();
        SectionHeaders = sectionHeaders.AsReadOnly();
    }

    /// <summary>
    /// Opens and parses an ELF file. Validates the header, reads program headers
    /// and section headers.
    /// </summary>
    /// <param name="path">Path to the ELF file.</param>
    /// <returns>A new ElfReader instance.</returns>
    /// <exception cref="InvalidDataException">The file is not a valid 64-bit little-endian ELF.</exception>
    public static ElfReader Open(string path)
    {
        FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            Elf64Header header = ReadStruct<Elf64Header>(stream, 0);
            if (!header.IsValid)
                throw new InvalidDataException($"Not a valid 64-bit little-endian ELF file: {path}");

            var programHeaders = ReadProgramHeaders(stream, header);
            var sectionHeaders = ReadSectionHeaders(stream, header);
            ResolveSectionNames(stream, header, sectionHeaders);

            return new ElfReader(path, stream, header, programHeaders, sectionHeaders);
        }
        catch
        {
            stream.Dispose();
            throw;
        }
    }

    /// <summary>
    /// Reads raw bytes from the file at the given offset. Thread-safe.
    /// </summary>
    /// <param name="fileOffset">Absolute file offset.</param>
    /// <param name="buffer">Buffer to read into.</param>
    /// <returns>Number of bytes actually read.</returns>
    public int ReadBytes(long fileOffset, Span<byte> buffer)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (fileOffset < 0 || fileOffset >= FileLength)
            return 0;

        lock (_lock)
        {
            _stream.Seek(fileOffset, SeekOrigin.Begin);
            return _stream.Read(buffer);
        }
    }

    /// <summary>
    /// Reads a blittable struct from the file at the given offset. Thread-safe.
    /// </summary>
    public T Read<T>(long fileOffset) where T : unmanaged
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        lock (_lock)
        {
            return ReadStruct<T>(_stream, fileOffset);
        }
    }

    /// <summary>
    /// Returns all program headers of the specified type.
    /// </summary>
    public IEnumerable<ElfProgramSegment> GetSegments(ElfProgramHeaderType type)
        => ProgramHeaders.Where(ph => ph.Type == type);

    /// <summary>
    /// Returns all PT_LOAD segments, sorted by virtual address.
    /// </summary>
    public IReadOnlyList<ElfProgramSegment> GetLoadSegments()
        => ProgramHeaders.Where(ph => ph.Type == ElfProgramHeaderType.Load)
            .OrderBy(ph => ph.VirtualAddress)
            .ToList()
            .AsReadOnly();

    /// <summary>
    /// Returns all PT_NOTE segments.
    /// </summary>
    public IReadOnlyList<ElfProgramSegment> GetNoteSegments()
        => ProgramHeaders.Where(ph => ph.Type == ElfProgramHeaderType.Note)
            .ToList()
            .AsReadOnly();

    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            _stream.Dispose();
        }
    }

    private static List<ElfProgramSegment> ReadProgramHeaders(FileStream stream, in Elf64Header header)
    {
        int count = header.ProgramHeaderCount;
        int entrySize = header.ProgramHeaderEntrySize;
        long offset = (long)header.ProgramHeaderOffset;

        if (count == 0 || entrySize == 0 || offset == 0)
            return [];

        int expectedSize = Unsafe.SizeOf<Elf64ProgramHeader>();
        if (entrySize < expectedSize)
            throw new InvalidDataException($"Program header entry size {entrySize} is smaller than expected {expectedSize}.");

        var result = new List<ElfProgramSegment>(count);
        for (int i = 0; i < count; i++)
        {
            var raw = ReadStruct<Elf64ProgramHeader>(stream, offset + (long)i * entrySize);
            result.Add(new ElfProgramSegment(in raw));
        }

        return result;
    }

    private static List<ElfSection> ReadSectionHeaders(FileStream stream, in Elf64Header header)
    {
        int count = header.SectionHeaderCount;
        int entrySize = header.SectionHeaderEntrySize;
        long offset = (long)header.SectionHeaderOffset;

        // Core dumps typically have no section headers — that's fine.
        if (count == 0 || entrySize == 0 || offset == 0)
            return [];

        int expectedSize = Unsafe.SizeOf<Elf64SectionHeader>();
        if (entrySize < expectedSize)
            throw new InvalidDataException($"Section header entry size {entrySize} is smaller than expected {expectedSize}.");

        var result = new List<ElfSection>(count);
        for (int i = 0; i < count; i++)
        {
            var raw = ReadStruct<Elf64SectionHeader>(stream, offset + (long)i * entrySize);
            result.Add(new ElfSection(in raw));
        }

        return result;
    }

    private static void ResolveSectionNames(FileStream stream, in Elf64Header header, List<ElfSection> sections)
    {
        if (sections.Count == 0 || header.SectionHeaderStringIndex == 0
            || header.SectionHeaderStringIndex >= sections.Count)
            return;

        var strTabSection = sections[header.SectionHeaderStringIndex];
        if (strTabSection.FileSize == 0 || strTabSection.FileSize > 10 * 1024 * 1024) // sanity: 10MB max
            return;

        byte[] strTab = new byte[strTabSection.FileSize];
        stream.Seek((long)strTabSection.FileOffset, SeekOrigin.Begin);
        stream.ReadExactly(strTab, 0, strTab.Length);

        foreach (var section in sections)
        {
            if (section.NameIndex < strTab.Length)
            {
                int end = Array.IndexOf<byte>(strTab, 0, (int)section.NameIndex);
                if (end < 0)
                    end = strTab.Length;
                section.Name = System.Text.Encoding.ASCII.GetString(strTab, (int)section.NameIndex, end - (int)section.NameIndex);
            }
        }
    }

    private static T ReadStruct<T>(FileStream stream, long offset) where T : unmanaged
    {
        int size = Unsafe.SizeOf<T>();
        Span<byte> buffer = stackalloc byte[size];
        stream.Seek(offset, SeekOrigin.Begin);
        stream.ReadExactly(buffer);
        return MemoryMarshal.Read<T>(buffer);
    }
}
