using System.Runtime.InteropServices;

namespace DacInterop;

// ============================================================================
// Enums from dacprivate.h / sospriv.idl
// ============================================================================

public enum DacpObjectType
{
    OBJ_STRING = 0,
    OBJ_FREE,
    OBJ_OBJECT,
    OBJ_ARRAY,
    OBJ_OTHER
}

public enum DacpAppDomainDataStage
{
    STAGE_CREATING,
    STAGE_READYFORMANAGEDCODE,
    STAGE_ACTIVE,
    STAGE_OPEN,
    STAGE_UNLOAD_REQUESTED,
    STAGE_EXITING,
    STAGE_EXITED,
    STAGE_FINALIZING,
    STAGE_FINALIZED,
    STAGE_HANDLETABLE_NOACCESS,
    STAGE_CLEARED,
    STAGE_COLLECTED,
    STAGE_CLOSED
}

public enum JITTypes
{
    TYPE_UNKNOWN = 0,
    TYPE_JIT,
    TYPE_PJIT,
    TYPE_INTERPRETER
}

public enum EHClauseType
{
    EHFault,
    EHFinally,
    EHFilter,
    EHTyped,
    EHUnknown
}

public enum CodeHeapType
{
    CODEHEAP_LOADER = 0,
    CODEHEAP_HOST,
    CODEHEAP_UNKNOWN
}

public enum ReJitFlags
{
    kUnknown,
    kRequested,
    kActive,
    kReverted,
}

public enum OptimizationTier
{
    OptimizationTier_Unknown,
    OptimizationTier_MinOptJitted,
    OptimizationTier_Optimized,
    OptimizationTier_QuickJitted,
    OptimizationTier_OptimizedTier1,
    OptimizationTier_ReadyToRun,
    OptimizationTier_OptimizedTier1OSR,
    OptimizationTier_QuickJittedInstrumented,
    OptimizationTier_OptimizedTier1Instrumented,
}

public enum ProfilerILModificationType
{
    Unmodified,
    ILModified,
    ReJITModified,
}

public enum SOSStackSourceType
{
    SOS_StackSourceIP,
    SOS_StackSourceFrame,
}

public enum SOSRefFlags
{
    SOSRefInterior = 1,
    SOSRefPinned = 2,
}

public enum MethodTableInitializationFlags
{
    Uninitialized = 0,
    Initialized = 1,
}

public enum LoaderHeapKind
{
    Normal = 0,
    ExplicitControl = 1,
}

// ============================================================================
// Constants
// ============================================================================

public static class DacConstants
{
    public const int DAC_NUMBERGENERATIONS = 4;
    public const int DAC_NUM_GC_DATA_POINTS = 9;
    public const int DAC_MAX_COMPACT_REASONS_COUNT = 11;
    public const int DAC_MAX_EXPAND_MECHANISMS_COUNT = 6;
    public const int DAC_MAX_GC_MECHANISM_BITS_COUNT = 2;
    public const int DAC_MAX_GLOBAL_GC_MECHANISMS_COUNT = 6;
}

// ============================================================================
// Structs from dacprivate.h
// All layouts must match the native definitions exactly.
// Verified against static_asserts in dacprivate.h.
// ============================================================================

/// <summary>sizeof = 0x60 (96 bytes)</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpObjectData
{
    public ulong MethodTable;
    public DacpObjectType ObjectType;       // 4 bytes + 4 padding
    public ulong Size;
    public ulong ElementTypeHandle;
    public uint ElementType;                // CorElementType
    public uint Rank;
    public ulong NumComponents;
    public ulong ComponentSize;
    public ulong ArrayDataPtr;
    public ulong ArrayBoundsPtr;
    public ulong ArrayLowerBoundsPtr;
    public ulong RCW;
    public ulong CCW;
}

/// <summary>sizeof = 0x38 (56 bytes)</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpExceptionObjectData
{
    public ulong Message;
    public ulong InnerException;
    public ulong StackTrace;
    public ulong WatsonBuckets;
    public ulong StackTraceString;
    public ulong RemoteStackTraceString;
    public int HResult;
    public int XCode;
}

/// <summary>sizeof = 0x28 (40 bytes)</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpUsefulGlobalsData
{
    public ulong ArrayMethodTable;
    public ulong StringMethodTable;
    public ulong ObjectMethodTable;
    public ulong ExceptionMethodTable;
    public ulong FreeMethodTable;
}

/// <summary>sizeof = 0x40 (64 bytes)</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpFieldDescData
{
    public uint Type;                       // CorElementType
    public uint SigType;                    // CorElementType
    public ulong MTOfType;
    public ulong ModuleOfType;
    public uint TokenOfType;                // mdTypeDef
    public uint FieldToken;                 // mdFieldDef
    public ulong MTOfEnclosingClass;
    public uint Offset;
    public int IsThreadLocal;               // BOOL
    public int IsContextLocal;              // BOOL
    public int IsStatic;                    // BOOL
    public ulong NextField;
}

/// <summary>sizeof = 0x18 (24 bytes)</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpMethodTableFieldData
{
    public ushort NumInstanceFields;
    public ushort NumStaticFields;
    public ushort NumThreadStaticFields;
    // 2 bytes padding before FirstField (8-byte aligned)
    public ulong FirstField;
    public ushort ContextStaticOffset;
    public ushort ContextStaticsSize;
    // 4 bytes padding to reach 24
}

/// <summary>sizeof = 0x10 (16 bytes)</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpMethodTableCollectibleData
{
    public ulong LoaderAllocatorObjectHandle;
    public int Collectible;                 // BOOL
    // 4 bytes padding
}

/// <summary>sizeof = 0x0C (12 bytes)</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpMethodTableTransparencyData
{
    public int HasCriticalTransparentInfo;   // BOOL
    public int IsCritical;                   // BOOL
    public int IsTreatAsSafe;                // BOOL
}

/// <summary>sizeof = 0x30 (48 bytes)</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpDomainLocalModuleData
{
    public ulong AppDomainAddr;
    public ulong ModuleID;
    public ulong ClassData;
    public ulong DynamicClassTable;
    public ulong GCStaticDataStart;
    public ulong NonGCStaticDataStart;
}

/// <summary>sizeof = 0x30 (48 bytes)</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpThreadLocalModuleData
{
    public ulong ThreadAddr;
    public ulong ModuleIndex;
    public ulong ClassData;
    public ulong DynamicClassTable;
    public ulong GCStaticDataStart;
    public ulong NonGCStaticDataStart;
}

/// <summary>sizeof = 0xa0 (160 bytes)</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpModuleData
{
    public ulong Address;
    public ulong PEAssembly;
    public ulong ILBase;
    public ulong MetadataStart;
    public ulong MetadataSize;
    public ulong Assembly;
    public int IsReflection;                // BOOL
    public int IsPEFile;                    // BOOL
    public ulong BaseClassIndex;
    public ulong ModuleID;
    public uint TransientFlags;
    // 4 bytes padding before next ulong
    public ulong TypeDefToMethodTableMap;
    public ulong TypeRefToMethodTableMap;
    public ulong MethodDefToDescMap;
    public ulong FieldDefToDescMap;
    public ulong MemberRefToDescMap;
    public ulong FileReferencesMap;
    public ulong ManifestModuleReferencesMap;
    public ulong LoaderAllocator;
    public ulong ThunkHeap;
    public ulong ModuleIndex;
}

/// <summary>sizeof = 0x48 (72 bytes)</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpMethodTableData
{
    public int IsFree;                      // BOOL
    // 4 bytes padding
    public ulong Module;
    public ulong Class;
    public ulong ParentMethodTable;
    public ushort NumInterfaces;
    public ushort NumMethods;
    public ushort NumVtableSlots;
    public ushort NumVirtuals;
    public uint BaseSize;
    public uint ComponentSize;
    public uint Token;                      // mdTypeDef
    public uint AttrClass;
    public int IsShared;                    // BOOL
    public int IsDynamic;                   // BOOL
    public int ContainsPointers;            // BOOL
    // 4 bytes padding to reach 72
}

/// <summary>sizeof = 0x38 (56 bytes)</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpThreadStoreData
{
    public int ThreadCount;
    public int UnstartedThreadCount;
    public int BackgroundThreadCount;
    public int PendingThreadCount;
    public int DeadThreadCount;
    // 4 bytes padding before FirstThread
    public ulong FirstThread;
    public ulong FinalizerThread;
    public ulong GCThread;
    public uint HostConfig;
    // 4 bytes padding
}

/// <summary>sizeof = 0x18 (24 bytes)</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpAppDomainStoreData
{
    public ulong SharedDomain;
    public ulong SystemDomain;
    public int DomainCount;
    // 4 bytes padding
}

/// <summary>sizeof = 0x18 (24 bytes)</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpCOMInterfacePointerData
{
    public ulong MethodTable;
    public ulong InterfacePtr;
    public ulong ComContext;
}

/// <summary>sizeof = 0x58 (88 bytes)</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpRCWData
{
    public ulong IdentityPointer;
    public ulong UnknownPointer;
    public ulong ManagedObject;
    public ulong JupiterObject;
    public ulong VTablePtr;
    public ulong CreatorThread;
    public ulong CtxCookie;
    public int RefCount;
    public int InterfaceCount;
    public int IsJupiterObject;             // BOOL
    public int IsSupportsIInspectable;      // BOOL
    public int IsAggregated;                // BOOL
    public int IsContained;                 // BOOL
    public int IsFreeThreaded;              // BOOL
    public int IsDisconnected;              // BOOL
}

/// <summary>sizeof = 0x48 (72 bytes)</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpCCWData
{
    public ulong OuterIUnknown;
    public ulong ManagedObject;
    public ulong Handle;
    public ulong CCWAddress;
    public int RefCount;
    public int InterfaceCount;
    public int IsNeutered;                  // BOOL
    public int JupiterRefCount;
    public int IsPegged;                    // BOOL
    public int IsGlobalPegged;              // BOOL
    public int HasStrongRef;                // BOOL
    public int IsExtendsCOMObject;          // BOOL
    public int IsAggregated;                // BOOL
    // 4 bytes padding to reach 72
}

/// <summary>sizeof = 0x48 (72 bytes)</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpAppDomainData
{
    public ulong AppDomainPtr;
    public ulong AppSecDesc;
    public ulong LowFrequencyHeap;
    public ulong HighFrequencyHeap;
    public ulong StubHeap;
    public ulong DomainLocalBlock;
    public ulong DomainLocalModules;
    public uint Id;
    public int AssemblyCount;
    public int FailedAssemblyCount;
    public DacpAppDomainDataStage AppDomainStage;
}

/// <summary>sizeof = 0x40 (64 bytes)</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpAssemblyData
{
    public ulong AssemblyPtr;
    public ulong ClassLoader;
    public ulong ParentDomain;
    public ulong DomainPtr;
    public ulong AssemblySecDesc;
    public int IsDynamic;                   // BOOL
    public uint ModuleCount;
    public uint LoadContext;
    public int IsDomainNeutral;             // BOOL
    public uint LocationFlags;
    // 4 bytes padding to reach 64
}

/// <summary>sizeof = 0x68 (104 bytes)</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpThreadData
{
    public uint CorThreadId;
    public uint OsThreadId;
    public int State;
    public uint PreemptiveGCDisabled;
    public ulong AllocContextPtr;
    public ulong AllocContextLimit;
    public ulong Context;
    public ulong Domain;
    public ulong Frame;
    public uint LockCount;
    // 4 bytes padding
    public ulong FirstNestedException;
    public ulong Teb;
    public ulong FiberData;
    public ulong LastThrownObjectHandle;
    public ulong NextThread;
}

/// <summary>sizeof = 24 bytes (embedded in DacpMethodDescData)</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpReJitData
{
    public ulong RejitID;
    public ReJitFlags Flags;
    // 4 bytes padding
    public ulong NativeCodeAddr;
}

/// <summary>sizeof = 24 bytes</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpReJitData2
{
    public uint RejitID;
    public ReJitFlags Flags;
    public ulong IL;
    public ulong ILCodeVersionNodePtr;
}

/// <summary>sizeof = 24 bytes</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpProfilerILData
{
    public ProfilerILModificationType Type;
    // 4 bytes padding
    public ulong IL;
    public uint RejitID;
    // 4 bytes padding
}

/// <summary>sizeof = 0x98 (152 bytes)</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpMethodDescData
{
    public int HasNativeCode;               // BOOL
    public int IsDynamic;                   // BOOL
    public ushort SlotNumber;
    // 6 bytes padding
    public ulong NativeCodeAddr;
    public ulong AddressOfNativeCodeSlot;
    public ulong MethodDescPtr;
    public ulong MethodTablePtr;
    public ulong ModulePtr;
    public uint MDToken;
    // 4 bytes padding
    public ulong GCInfo;
    public ulong GCStressCodeCopy;
    public ulong ManagedDynamicMethodObject;
    public ulong RequestedIP;
    public DacpReJitData RejitDataCurrent;
    public DacpReJitData RejitDataRequested;
    public uint JittedRejitVersions;
    // 4 bytes padding
}

/// <summary>sizeof = 0x0C (12 bytes)</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpMethodDescTransparencyData
{
    public int HasCriticalTransparentInfo;   // BOOL
    public int IsCritical;                   // BOOL
    public int IsTreatAsSafe;                // BOOL
}

/// <summary>sizeof = 24 bytes</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpTieredVersionData
{
    public ulong NativeCodeAddr;
    public OptimizationTier Tier;
    // 4 bytes padding
    public ulong NativeCodeVersionNodePtr;
}

/// <summary>sizeof = 0x38 (56 bytes)</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpCodeHeaderData
{
    public ulong GCInfo;
    public JITTypes JITType;
    // 4 bytes padding
    public ulong MethodDescPtr;
    public ulong MethodStart;
    public uint MethodSize;
    // 4 bytes padding
    public ulong ColdRegionStart;
    public uint ColdRegionSize;
    public uint HotRegionSize;
}

/// <summary>sizeof = 0x18 (24 bytes)</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpWorkRequestData
{
    public ulong Function;
    public ulong Context;
    public ulong NextWorkRequest;
}

/// <summary>sizeof = 0x18 (24 bytes)</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpHillClimbingLogEntry
{
    public uint TickCount;
    public int Transition;
    public int NewControlSetting;
    public int LastHistoryCount;
    public double LastHistoryMean;
}

/// <summary>sizeof = 0x58 (88 bytes)</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpThreadpoolData
{
    public int CpuUtilization;
    public int NumIdleWorkerThreads;
    public int NumWorkingWorkerThreads;
    public int NumRetiredWorkerThreads;
    public int MinLimitTotalWorkerThreads;
    public int MaxLimitTotalWorkerThreads;
    public ulong FirstUnmanagedWorkRequest;
    public ulong HillClimbingLog;
    public int HillClimbingLogFirstIndex;
    public int HillClimbingLogSize;
    public uint NumTimers;
    public int NumCPThreads;
    public int NumFreeCPThreads;
    public int MaxFreeCPThreads;
    public int NumRetiredCPThreads;
    public int MaxLimitTotalCPThreads;
    public int CurrentLimitTotalCPThreads;
    public int MinLimitTotalCPThreads;
    public ulong AsyncTimerCallbackCompletionFPtr;
}

/// <summary>sizeof = 0x20 (32 bytes)</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpGenerationData
{
    public ulong StartSegment;
    public ulong AllocationStart;
    public ulong AllocContextPtr;
    public ulong AllocContextLimit;
}

/// <summary>sizeof = 0x10 (16 bytes)</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpAllocData
{
    public ulong AllocBytes;
    public ulong AllocBytesLoh;
}

/// <summary>sizeof = 0x40 (64 bytes)</summary>
[StructLayout(LayoutKind.Sequential)]
public unsafe struct DacpGenerationAllocData
{
    public fixed byte _data[64]; // DacpAllocData[DAC_NUMBERGENERATIONS] = 4 * 16

    public readonly DacpAllocData GetAllocData(int index)
    {
        if ((uint)index >= DacConstants.DAC_NUMBERGENERATIONS)
            throw new ArgumentOutOfRangeException(nameof(index));
        fixed (byte* ptr = _data)
            return ((DacpAllocData*)ptr)[index];
    }
}

/// <summary>sizeof = 0x120 (288 bytes)</summary>
[StructLayout(LayoutKind.Sequential)]
public unsafe struct DacpGcHeapDetails
{
    public ulong HeapAddr;
    public ulong AllocAllocated;
    public ulong MarkArray;
    public ulong CurrentCGcState;
    public ulong NextSweepObj;
    public ulong SavedSweepEphemeralSeg;
    public ulong SavedSweepEphemeralStart;
    public ulong BackgroundSavedLowestAddress;
    public ulong BackgroundSavedHighestAddress;

    // DacpGenerationData[DAC_NUMBERGENERATIONS] = 4 * 32 = 128 bytes
    public DacpGenerationData GenerationTable0;
    public DacpGenerationData GenerationTable1;
    public DacpGenerationData GenerationTable2;
    public DacpGenerationData GenerationTable3;

    public ulong EphemeralHeapSegment;

    // CLRDATA_ADDRESS[DAC_NUMBERGENERATIONS + 3] = 7 * 8 = 56 bytes
    public ulong FinalizationFillPointers0;
    public ulong FinalizationFillPointers1;
    public ulong FinalizationFillPointers2;
    public ulong FinalizationFillPointers3;
    public ulong FinalizationFillPointers4;
    public ulong FinalizationFillPointers5;
    public ulong FinalizationFillPointers6;

    public ulong LowestAddress;
    public ulong HighestAddress;
    public ulong CardTable;

    public readonly DacpGenerationData GetGenerationTable(int index) => index switch
    {
        0 => GenerationTable0,
        1 => GenerationTable1,
        2 => GenerationTable2,
        3 => GenerationTable3,
        _ => throw new ArgumentOutOfRangeException(nameof(index))
    };

    public readonly ulong GetFinalizationFillPointer(int index) => index switch
    {
        0 => FinalizationFillPointers0,
        1 => FinalizationFillPointers1,
        2 => FinalizationFillPointers2,
        3 => FinalizationFillPointers3,
        4 => FinalizationFillPointers4,
        5 => FinalizationFillPointers5,
        6 => FinalizationFillPointers6,
        _ => throw new ArgumentOutOfRangeException(nameof(index))
    };
}

/// <summary>sizeof = 0x10 (16 bytes)</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpGcHeapData
{
    public int IsServerMode;                // BOOL
    public int GcStructuresValid;           // BOOL
    public uint HeapCount;
    public uint MaxGeneration;
}

/// <summary>sizeof = 0x58 (88 bytes)</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpHeapSegmentData
{
    public ulong SegmentAddr;
    public ulong Allocated;
    public ulong Committed;
    public ulong Reserved;
    public ulong Used;
    public ulong Mem;
    public ulong Next;
    public ulong GcHeap;
    public ulong HighAllocMark;
    public ulong Flags;                     // size_t on x64 = 8 bytes
    public ulong BackgroundAllocated;
}

/// <summary>sizeof = 0x38 (56 bytes)</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpOomData
{
    public int Reason;
    // 4 bytes padding
    public ulong AllocSize;
    public ulong AvailablePagefileMb;
    public ulong GcIndex;
    public int Fgm;
    // 4 bytes padding
    public ulong Size;
    public int IsLoh;                       // BOOL
    // 4 bytes padding
}

/// <summary>sizeof = 272 bytes</summary>
[StructLayout(LayoutKind.Sequential)]
public unsafe struct DacpGCInterestingInfoData
{
    // size_t arrays — 8 bytes each on x64
    public fixed ulong InterestingDataPoints[9];    // DAC_NUM_GC_DATA_POINTS
    public fixed ulong CompactReasons[11];          // DAC_MAX_COMPACT_REASONS_COUNT
    public fixed ulong ExpandMechanisms[6];         // DAC_MAX_EXPAND_MECHANISMS_COUNT
    public fixed ulong BitMechanisms[2];            // DAC_MAX_GC_MECHANISM_BITS_COUNT
    public fixed ulong GlobalMechanisms[6];         // DAC_MAX_GLOBAL_GC_MECHANISMS_COUNT
}

/// <summary>sizeof = 0x20 (32 bytes)</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpGcHeapAnalyzeData
{
    public ulong HeapAddr;
    public ulong InternalRootArray;
    public ulong InternalRootArrayIndex;
    public int HeapAnalyzeSuccess;          // BOOL
    // 4 bytes padding
}

/// <summary>sizeof = 0x48 (72 bytes)</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpSyncBlockData
{
    public ulong Object;
    public int IsFree;                      // BOOL
    // 4 bytes padding
    public ulong SyncBlockPointer;
    public uint COMFlags;
    public uint MonitorHeld;
    public uint Recursion;
    // 4 bytes padding
    public ulong HoldingThread;
    public uint AdditionalThreadCount;
    // 4 bytes padding
    public ulong AppDomainPtr;
    public uint SyncBlockCount;
    // 4 bytes padding
}

/// <summary>sizeof = 0x28 (40 bytes)</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpSyncBlockCleanupData
{
    public ulong SyncBlockPointer;
    public ulong NextSyncBlock;
    public ulong BlockRCW;
    public ulong BlockClassFactory;
    public ulong BlockCCW;
}

/// <summary>sizeof = 0x58 (88 bytes)</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DACEHInfo
{
    public EHClauseType ClauseType;
    // 4 bytes padding
    public ulong TryStartOffset;
    public ulong TryEndOffset;
    public ulong HandlerStartOffset;
    public ulong HandlerEndOffset;
    public int IsDuplicateClause;           // BOOL
    // 4 bytes padding
    public ulong FilterOffset;
    public int IsCatchAllHandler;           // BOOL
    // 4 bytes padding
    public ulong ModuleAddr;
    public ulong MtCatch;
    public uint TokCatch;                   // mdToken
    // 4 bytes padding
}

/// <summary>sizeof = 0x08 (8 bytes)</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpGetModuleAddress
{
    public ulong ModulePtr;
}

/// <summary>sizeof = 56 bytes</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpGetModuleData
{
    public int IsDynamic;                   // BOOL
    public int IsInMemory;                  // BOOL
    public int IsFileLayout;                // BOOL
    // 4 bytes padding
    public ulong PEAssembly;
    public ulong LoadedPEAddress;
    public ulong LoadedPESize;
    public ulong InMemoryPdbAddress;
    public ulong InMemoryPdbSize;
}

/// <summary>sizeof = 0x08 (8 bytes)</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpFrameData
{
    public ulong FrameAddr;
}

/// <summary>sizeof = 0x18 (24 bytes)</summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpJitManagerInfo
{
    public ulong ManagerAddr;
    public uint CodeType;
    // 4 bytes padding
    public ulong HeapList;
}

/// <summary>
/// sizeof = 0x18 (24 bytes). Contains a union: LoaderHeap (CODEHEAP_LOADER) or
/// BaseAddr+CurrentAddr (CODEHEAP_HOST) share the same memory.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public struct DacpJitCodeHeapInfo
{
    public uint CodeHeapType;
    // 4 bytes padding
    public ulong LoaderHeapOrBaseAddr;      // LoaderHeap if CODEHEAP_LOADER, baseAddr if CODEHEAP_HOST
    public ulong HostDataCurrentAddr;       // Only valid if CODEHEAP_HOST
}

// ============================================================================
// Structs from sospriv.idl
// ============================================================================

/// <summary>Handle data returned by ISOSHandleEnum.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct SOSHandleData
{
    public ulong AppDomain;
    public ulong Handle;
    public ulong Secondary;
    public uint Type;
    public int StrongReference;             // BOOL
    public uint RefCount;
    public uint JupiterRefCount;
    public int IsPegged;                    // BOOL
}

/// <summary>Stack reference data returned by ISOSStackRefEnum.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct SOSStackRefData
{
    public int HasRegisterInformation;      // BOOL
    public int Register;
    public int Offset;
    // 4 bytes padding
    public ulong Address;
    public ulong Object;
    public uint Flags;
    public SOSStackSourceType SourceType;
    public ulong Source;
    public ulong StackPointer;
}

/// <summary>Stack reference error returned by ISOSStackRefEnum.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct SOSStackRefError
{
    public SOSStackSourceType SourceType;
    // 4 bytes padding
    public ulong Source;
    public ulong StackPointer;
}

/// <summary>Memory region returned by ISOSMemoryEnum.</summary>
[StructLayout(LayoutKind.Sequential)]
public struct SOSMemoryRegion
{
    public ulong Start;
    public ulong Size;
    public ulong ExtraData;
    public int Heap;
    // 4 bytes padding
}

/// <summary>Method data returned by ISOSMethodEnum (ISOSDacInterface15).</summary>
[StructLayout(LayoutKind.Sequential)]
public struct SOSMethodData
{
    public ulong MethodDesc;
    public ulong Entrypoint;
    public ulong DefiningMethodTable;
    public ulong DefiningModule;
    public uint Token;
    public uint Slot;
}
