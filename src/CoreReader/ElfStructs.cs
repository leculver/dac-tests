using System.Runtime.InteropServices;

namespace CoreReader;

/// <summary>ELF file class (32-bit vs 64-bit).</summary>
public enum ElfClass : byte
{
    None = 0,
    Class32 = 1,
    Class64 = 2,
}

/// <summary>ELF data encoding (endianness).</summary>
public enum ElfData : byte
{
    None = 0,
    LittleEndian = 1,
    BigEndian = 2,
}

/// <summary>ELF file type.</summary>
public enum ElfType : ushort
{
    None = 0,
    Relocatable = 1,
    Executable = 2,
    Shared = 3,
    Core = 4,
}

/// <summary>ELF machine architecture.</summary>
public enum ElfMachine : ushort
{
    None = 0,
    EM_386 = 3,
    EM_ARM = 40,
    EM_X86_64 = 62,
    EM_AARCH64 = 183,
    EM_RISCV = 243,
    EM_LOONGARCH = 258,
}

/// <summary>ELF program header type.</summary>
public enum ElfProgramHeaderType : uint
{
    Null = 0,
    Load = 1,
    Dynamic = 2,
    Interp = 3,
    Note = 4,
    Shlib = 5,
    Phdr = 6,
}

/// <summary>ELF program header flags.</summary>
[Flags]
public enum ElfProgramHeaderFlags : uint
{
    Executable = 1,
    Writable = 2,
    Readable = 4,
}

/// <summary>ELF section header type.</summary>
public enum ElfSectionHeaderType : uint
{
    Null = 0,
    ProgBits = 1,
    SymTab = 2,
    StrTab = 3,
    Rela = 4,
    Hash = 5,
    Dynamic = 6,
    Note = 7,
    NoBits = 8,
    Rel = 9,
    ShLib = 10,
    DynSym = 11,
}

/// <summary>ELF note type (from core dumps).</summary>
public enum ElfNoteType : uint
{
    PrStatus = 1,
    PrFpReg = 2,
    PrPsInfo = 3,
    TaskStruct = 4,
    Auxv = 6,
    File = 0x46494c45, // "FILE" in ASCII
}

/// <summary>Raw 64-bit ELF file header (Elf64_Ehdr), 64 bytes.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public readonly struct Elf64Header
{
    // e_ident[16]
    public readonly uint Magic;           // 0x7F 'E' 'L' 'F'
    public readonly ElfClass Class;       // EI_CLASS
    public readonly ElfData Data;         // EI_DATA
    public readonly byte Version;         // EI_VERSION
    public readonly byte OsAbi;           // EI_OSABI
    public readonly ulong Padding;        // EI_ABIVERSION + padding (8 bytes)

    // Remainder of Elf64_Ehdr
    public readonly ElfType Type;         // e_type
    public readonly ElfMachine Machine;   // e_machine
    public readonly uint ElfVersion;      // e_version
    public readonly ulong EntryPoint;     // e_entry
    public readonly ulong ProgramHeaderOffset;   // e_phoff
    public readonly ulong SectionHeaderOffset;   // e_shoff
    public readonly uint Flags;           // e_flags
    public readonly ushort HeaderSize;    // e_ehsize
    public readonly ushort ProgramHeaderEntrySize;   // e_phentsize
    public readonly ushort ProgramHeaderCount;       // e_phnum
    public readonly ushort SectionHeaderEntrySize;   // e_shentsize
    public readonly ushort SectionHeaderCount;       // e_shnum
    public readonly ushort SectionHeaderStringIndex;  // e_shstrndx

    public const uint ElfMagic = 0x464C457F; // "\x7FELF" little-endian

    public bool IsValid => Magic == ElfMagic && Data == ElfData.LittleEndian && Class == ElfClass.Class64;
}

/// <summary>Raw 64-bit ELF program header (Elf64_Phdr), 56 bytes.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct Elf64ProgramHeader
{
    public ElfProgramHeaderType Type;       // p_type
    public ElfProgramHeaderFlags Flags;     // p_flags
    public ulong FileOffset;                // p_offset
    public ulong VirtualAddress;            // p_vaddr
    public ulong PhysicalAddress;           // p_paddr
    public ulong FileSize;                  // p_filesz
    public ulong VirtualSize;               // p_memsz
    public ulong Alignment;                 // p_align
}

/// <summary>Raw 64-bit ELF section header (Elf64_Shdr), 64 bytes.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct Elf64SectionHeader
{
    public uint NameIndex;                  // sh_name
    public ElfSectionHeaderType Type;       // sh_type
    public ulong Flags;                     // sh_flags
    public ulong VirtualAddress;            // sh_addr
    public ulong FileOffset;                // sh_offset
    public ulong FileSize;                  // sh_size
    public uint Link;                       // sh_link
    public uint Info;                       // sh_info
    public ulong Alignment;                 // sh_addralign
    public ulong EntrySize;                 // sh_entsize
}

/// <summary>ELF note header (Elf64_Nhdr / Elf32_Nhdr — same layout).</summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct ElfNoteHeader
{
    public uint NameSize;     // n_namesz
    public uint DescSize;     // n_descsz
    public ElfNoteType Type;  // n_type
}

/// <summary>Signal info embedded in prstatus (si_signo, si_code, si_errno).</summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct ElfSignalInfo
{
    public int SignalNumber;
    public int Code;
    public int Errno;
}

/// <summary>64-bit timeval (tv_sec, tv_usec) — each is a long on LP64.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct ElfTimeval64
{
    public long Seconds;
    public long Microseconds;
}

/// <summary>x86_64 user_regs_struct — 27 registers, 216 bytes total.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct ElfRegSetX64
{
    public ulong R15, R14, R13, R12, Rbp, Rbx, R11, R10, R9, R8;
    public ulong Rax, Rcx, Rdx, Rsi, Rdi;
    public ulong OrigRax;
    public ulong Rip, CS, EFlags, Rsp, SS;
    public ulong FSBase, GSBase;
    public ulong DS, ES, FS, GS;
}

/// <summary>
/// x86_64 elf_prstatus — one per thread in the core dump.
/// Layout must match the Linux kernel's struct elf_prstatus exactly.
/// </summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct ElfPrStatusX64
{
    public ElfSignalInfo SignalInfo;     // 12 bytes
    public short CurrentSignal;          // 2 bytes
    public ushort Padding;               // 2 bytes (alignment to 8)
    public ulong SignalsPending;         // 8 bytes
    public ulong SignalsHeld;            // 8 bytes
    public uint Pid;                     // Thread ID
    public uint PPid;
    public uint PGrp;                    // Process ID (for first thread)
    public uint Sid;
    public ElfTimeval64 UserTime;        // 16 bytes
    public ElfTimeval64 SystemTime;      // 16 bytes
    public ElfTimeval64 CUserTime;       // 16 bytes
    public ElfTimeval64 CSystemTime;     // 16 bytes
    public ElfRegSetX64 Registers;       // 216 bytes
    public int FPValid;                  // 4 bytes
}

/// <summary>Auxiliary vector entry (Elf64_auxv_t).</summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct ElfAuxv64
{
    public ulong Type;
    public ulong Value;
}

/// <summary>Common auxiliary vector types.</summary>
public enum ElfAuxvType : ulong
{
    Null = 0,
    Phdr = 3,
    PhEnt = 4,
    PhNum = 5,
    PageSz = 6,
    Base = 7,
    Entry = 9,
    Uid = 11,
    EUid = 12,
    Gid = 13,
    EGid = 14,
    Platform = 15,
    HwCap = 16,
    ClkTck = 17,
    SysInfoEHdr = 33,
}

/// <summary>NT_FILE header — count of entries and page size.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct ElfFileTableHeader64
{
    public ulong EntryCount;
    public ulong PageSize;
}

/// <summary>NT_FILE entry — virtual address range and file page offset.</summary>
[StructLayout(LayoutKind.Sequential, Pack = 1)]
public struct ElfFileTableEntry64
{
    public ulong Start;
    public ulong Stop;
    public ulong PageOffset;
}
