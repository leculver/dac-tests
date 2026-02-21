# DAC Linux Hardening — Testing Spec

## Problem

The .NET DAC (Data Access Component) crashes on Linux when given benign-but-unexpected inputs via the ISOSDacInterface* private interfaces (see [dotnet/runtime#124640](https://github.com/dotnet/runtime/issues/124640)). These crashes take down diagnostic tools like SOS and ClrMD. We need to systematically find every crash-inducing input across the entire DAC surface so we can fix them in the runtime.

## Approach

Build a standalone C# project that:
1. Generates a Linux coredump from a simple .NET app (using the locally built runtime from `d:\work\runtime`)
2. Reads that coredump via a clean, standalone ELF core file reader
3. Loads the DAC and creates the COM interfaces (ISOSDacInterface*, IXCLRDataProcess)
4. Systematically tests every function the diagnostic ecosystem actually uses, with both valid and adversarial inputs

The project lives in `./projects/dac-linux-hardening/` and uses xUnit. Target framework is `net11.0` to match the `d:\work\runtime` checkout.

## Execution Environment

- **Platform**: Linux x64 via WSL2
- **Runtime**: Locally built from `d:\work\runtime` (Checked or Debug build)
- **DAC binary**: From the runtime build artifacts (e.g. `artifacts/bin/coreclr/linux.x64.Debug/libmscordaccore.so`)
- **Dumps output**: `./tmp/dac/` (relative to work root) — dumps are kept, never cleaned up

## Phase 1: Infrastructure

### Task 1.1: Test Coredump Generator

Create a minimal .NET console app (`projects/dac-linux-hardening/tools/CrashApp/`) that:
- Allocates some objects (strings, arrays, a few types) to populate the GC heap
- Has a few threads with interesting stacks
- Creates some static fields, generic types, etc. for variety
- Throws an unhandled exception to crash

A shell script (`generate-coredump.sh`) wraps this:
- Sets `DOTNET_DbgEnableMiniDump=1`, `DOTNET_DbgMiniDumpType=4`, `DOTNET_DbgMiniDumpName=./tmp/dac/%e.%p.%t.dmp`
- Sets `DOTNET_EnableCrashReport=1`, `DOTNET_CreateDumpDiagnostics=1`
- Does **NOT** use `ulimit -c` or modify `/proc/sys/kernel/core_pattern` — createdump handles everything
- Runs the crash app using the locally built runtime host
- Copies the resulting dump to a known location for tests

### Task 1.2: ELF Core File Reader

Build a standalone, thread-safe Linux coredump reader in `projects/dac-linux-hardening/src/CoreReader/`:

- **ElfReader.cs** — Parses ELF header, program headers, section headers
- **CoreDumpReader.cs** — Reads PT_NOTE segments (PR_STATUS for threads, NT_AUXV, NT_FILE)
- **MemoryReader.cs** — Implements virtual address → file offset mapping via PT_LOAD segments, provides `ReadMemory(ulong address, Span<byte> buffer)` and `GetMemoryRanges()`

Key requirements:
- Thread-safe: all read operations take a lock (giant lock is fine)
- No ClrMD dependency — standalone implementation
- Use `BinaryReader` / `Span<T>` / `MemoryMappedFile` for I/O
- Reference ClrMD's `ElfCoreFile.cs`, `ElfFile.cs`, and `CoredumpReader.cs` for structure, but write clean

### Task 1.3: DAC Data Target (COM Callback Implementation)

Implement the callback interfaces the DAC calls into, in `projects/dac-linux-hardening/src/DacInterop/`:

The DAC constructor takes an `ICLRDataTarget` and optionally QIs for:
- **ICLRDataTarget** — `GetMachineType`, `GetPointerSize`, `GetImageBase`, `ReadVirtual`, `WriteVirtual`, `GetTLSValue`, `SetTLSValue`, `GetCurrentThreadID`, `GetThreadContext`, `SetThreadContext`, `Request`
- **ICLRDataTarget2** — `AllocVirtual`, `FreeVirtual` (extend ICLRDataTarget)
- **ICLRDataTarget3** — `GetExceptionRecord`, `GetExceptionContextRecord`, `GetExceptionThreadID` (extend ICLRDataTarget2)
- **IXCLRDataTarget3** — `GetMetaData` (separate interface, same QI)

Implement using `ComWrappers` + `[UnmanagedCallersOnly]` static methods:
- Build the vtable manually with function pointers
- Use `ComInterfaceDispatch` to get back to managed state
- Back the implementation with the core reader from Task 1.2
- For `GetMetaData`: load metadata from the ELF core's mapped files or return E_NOTIMPL initially

### Task 1.4: DAC Loader

In `projects/dac-linux-hardening/src/DacInterop/DacLoader.cs`:

- `NativeLibrary.Load(dacPath)` to load `libmscordaccore.so`
- `NativeLibrary.GetExport(handle, "CLRDataCreateInstance")` to get the entry point
- Call `CLRDataCreateInstance` with the IID for `IXCLRDataProcess` and our data target
- QI the result for `ISOSDacInterface` through `ISOSDacInterface16`
- Return a wrapper object that holds all the interface pointers

### Task 1.5: Managed COM Interface Wrappers

Implement managed wrappers for every DAC interface we consume, using `IDynamicInterfaceCastable` + `ComWrappers`. Minimal unsafe code — use function pointers and `ComInterfaceDispatch` where possible.

Each interface gets its own file in `projects/dac-linux-hardening/src/DacInterop/Interfaces/`.

#### IXCLRDataProcess (from xclrdata.idl) — only methods ClrMD uses:
- `Flush`
- `QueryInterface` (for obtaining ISOSDacInterface*)

#### ISOSDacInterface (sospriv.idl) — all methods used by ClrMD/diagnostics:

**ISOSDacInterface** (UUID: `436f00f2-b42a-4b9f-870c-e73db66ae930`):
- GetThreadStoreData
- GetAppDomainStoreData, GetAppDomainList, GetAppDomainData, GetAppDomainName
- GetAssemblyList, GetAssemblyData, GetAssemblyName
- GetModule, GetModuleData, TraverseModuleMap, GetAssemblyModuleList, GetILForModule
- GetThreadData, GetThreadFromThinlockID, GetStackLimits
- GetMethodDescData, GetMethodDescPtrFromIP, GetMethodDescName, GetMethodDescPtrFromFrame, GetMethodDescFromToken
- GetCodeHeaderData, GetJitManagerList, GetJitHelperFunctionName
- GetThreadpoolData, GetWorkRequestData
- GetObjectData, GetObjectStringData, GetObjectClassName
- GetMethodTableName, GetMethodTableData, GetMethodTableSlot, GetMethodTableFieldData
- GetMethodTableForEEClass
- GetFieldDescData
- GetFrameName
- GetPEFileBase, GetPEFileName
- GetGCHeapData, GetGCHeapList, GetGCHeapDetails, GetGCHeapStaticData, GetHeapSegmentData
- GetOOMData, GetOOMStaticData, GetHeapAnalyzeData, GetHeapAnalyzeStaticData
- GetDomainLocalModuleData, GetDomainLocalModuleDataFromAppDomain, GetDomainLocalModuleDataFromModule
- GetThreadLocalModuleData
- GetSyncBlockData, GetSyncBlockCleanupData
- GetHandleEnum, GetHandleEnumForTypes, GetHandleEnumForGC
- TraverseEHInfo, GetNestedExceptionData
- GetStressLogAddress
- TraverseLoaderHeap, GetCodeHeapList, TraverseVirtCallStubHeap
- GetUsefulGlobals, GetClrWatsonBuckets, GetTLSIndex, GetDacModuleHandle
- GetRCWData, GetRCWInterfaces, GetCCWData, GetCCWInterfaces
- GetStackReferences, GetRegisterName
- GetThreadAllocData, GetHeapAllocData

**ISOSDacInterface2** (UUID: `A16026EC-96F4-40BA-87FB-5575986FB7AF`):
- GetObjectExceptionData
- IsRCWDCOMProxy

**ISOSDacInterface3** (UUID: `B08C5CDC-FD8A-49C5-AB38-5FEEF35235B4`):
- GetGCInterestingInfoData, GetGCInterestingInfoStaticData, GetGCGlobalMechanisms

**ISOSDacInterface4** (UUID: `74B9D34C-A612-4B07-93DD-5462178FCE11`):
- GetClrNotification

**ISOSDacInterface5** (UUID: `127d6abe-6c86-4e48-8e7b-220781c58101`):
- GetTieredVersions

**ISOSDacInterface6** (UUID: `11206399-4B66-4EDB-98EA-85654E59AD45`):
- GetMethodTableCollectibleData

**ISOSDacInterface7** (UUID: `c1020dde-fe98-4536-a53b-f35a74c327eb`):
- GetPendingReJITID, GetReJITInformation, GetProfilerModifiedILInformation, GetMethodsWithProfilerModifiedIL

**ISOSDacInterface8** (UUID: `c12f35a9-e55c-4520-a894-b3dc5165dfce`):
- GetNumberGenerations, GetGenerationTable, GetFinalizationFillPointers
- GetGenerationTableSvr, GetFinalizationFillPointersSvr
- GetAssemblyLoadContext

**ISOSDacInterface9** (UUID: `4eca42d8-7e7b-4c8a-a116-7bfbf6929267`):
- GetBreakingChangeVersion

**ISOSDacInterface10** (UUID: `90B8FCC3-7251-4B0A-AE3D-5C13A67EC9AA`):
- GetObjectComWrappersData, IsComWrappersCCW, GetComWrappersCCWData, IsComWrappersRCW, GetComWrappersRCWData

**ISOSDacInterface11** (UUID: `96BA1DB9-14CD-4492-8065-1CAAECF6E5CF`):
- IsTrackedType, GetTaggedMemory

**ISOSDacInterface12** (UUID: `1b93bacc-8ca4-432d-943a-3e6e7ec0b0a3`):
- GetGlobalAllocationContext

**ISOSDacInterface13** (UUID: `3176a8ed-597b-4f54-a71f-83695c6a8c5e`):
- TraverseLoaderHeap (overload with LoaderHeapKind), GetDomainLoaderAllocator
- GetLoaderAllocatorHeapNames, GetLoaderAllocatorHeaps
- GetHandleTableMemoryRegions, GetGCBookkeepingMemoryRegions, GetGCFreeRegions
- LockedFlush

**ISOSDacInterface14** (UUID: `9aa22aca-6dc6-4a0c-b4e0-70d2416b9837`):
- GetStaticBaseAddress, GetThreadStaticBaseAddress, GetMethodTableInitializationFlags

**ISOSDacInterface15** (UUID: `7ed81261-52a9-4a23-a358-c3313dea30a8`):
- GetMethodTableSlotEnumerator

**ISOSDacInterface16** (UUID: `4ba12ff8-daac-4e43-ac56-98cf8d5c595d`):
- GetGCDynamicAdaptationMode

### Task 1.6: Smoke Test

A single xUnit test that:
1. Opens the test coredump
2. Creates the data target
3. Loads the DAC
4. Obtains IXCLRDataProcess
5. QIs for ISOSDacInterface
6. Calls `GetThreadStoreData` and verifies it returns S_OK with non-zero data
7. Calls `Flush` on IXCLRDataProcess

This validates the entire infrastructure before systematic testing begins.

## Phase 2: Systematic Function Testing

### Test Organization

One test class per ISOSDacInterface method (or logical group if tightly coupled). Each class lives in a file under `tests/DacTests/`. Do **not** create one file per method — group by interface:
- `ISOSDacInterfaceTests.cs` — base interface methods (split into partial classes if too large)
- `ISOSDacInterface2Tests.cs` — etc.

Each method gets up to 3 test methods (some may be skipped if the API is defunct/unreachable):

#### Test Category 1: Normal Usage (`[Fact]` or `[Theory]`)
Call the API the way a diagnostic tool would. Most APIs flow from others — e.g., get a MethodTable from `GetMethodTableData`, then pass it to `GetMethodTableName`. Use real addresses discovered from earlier API calls.

If the API is old/defunct/hard to exercise meaningfully (e.g., `GetDomainFromContext`, `GetTLSIndex`), do **not** write a test for it. Instead, add a code comment in the test class noting the method name and why no test was written (e.g., `// GetDomainFromContext — not tested: AppDomains removed in .NET Core, always returns E_NOTIMPL`). No `[Skip]` or `[Fact]` — just a comment.

#### Test Category 2: Null/Empty/Negative Inputs (`[Fact]`)
For every pointer parameter, test with `null` / `IntPtr.Zero`. For every length parameter, test with `0` and `-1`. Test every combination of null output pointers when there are multiple. The API should return an error HRESULT (E_INVALIDARG, E_FAIL, etc.) but **must not crash**.

Put all combinations in a single test method per function unless there's a reason to split.

#### Test Category 3: Garbage Target Addresses (`[Fact]`)
For every parameter that represents a **target process pointer** (MethodTable, module address, thread address, object address, etc.), call with:
1. An address not allocated in the target process (e.g., `0xDEAD_0000_BEEF_0000`) — above 0x10000
2. A wild pointer: a valid address in the target that points to unrelated data. Be smart about this — use an address from a *different* heap than the function expects: for functions that take runtime/loader structures (MethodTable, MethodDesc, Module, etc.), use an address in the middle of the GC heap; for functions that take GC object addresses, use an address on the loader heap. The goal is to avoid accidentally handing it valid data. Don't overthink it — it's unlikely a valid MethodDesc lives on the GC heap — just make a reasonable effort.
3. An offset address: take a real, valid address and add `0x16` to it
4. A misaligned address: take a real, valid address and add `0x15` to it

The function should return an error HRESULT but **must not crash**.

### Crash Handling Protocol

1. **Before running tests**: Set environment variables for dump collection:
   ```bash
   export DOTNET_DbgEnableMiniDump=1
   export DOTNET_DbgMiniDumpType=4
   export DOTNET_DbgMiniDumpName="./tmp/dac/%e.%p.%t.dmp"
   export DOTNET_EnableCrashReport=1
   export DOTNET_CreateDumpDiagnostics=1
   ```
   Do **NOT** set `ulimit -c` or modify kernel core_pattern.

2. **When a test crashes** (process dies, test runner exits abnormally):
   - Find the dump in `./tmp/dac/`
   - Debug with LLDB: load the dump, get the crashing stack, identify the DAC function that AV'd
   - Add a large comment block to the test explaining:
     - What input caused the crash
     - The crashing stack from LLDB
     - The root cause (null deref, bad pointer chase, etc.)
     - The relative path to the dump from the work directory (e.g., `tmp/dac/testhost.1234.1708432800.dmp`)
   - Mark the test with `[Fact(Skip = "DAC crash: <brief description>")]`
   - Move on to the next function

### Ralph Loop Execution Strategy

The loop works on **one function at a time**, in order:

1. Pick the next untested ISOSDacInterface method
2. Write all 3 test categories for it
3. Run the tests
4. If a crash occurs, debug it, annotate the test, skip it
5. Commit progress
6. **End the iteration** so the next loop invocation picks up the next function

For infrastructure (Phase 1), the loop may work on:
- One interface at a time (e.g., implement ISOSDacInterface wrapper, then ISOSDacInterface2, etc.)
- The coredump reader as a whole (or in a few discrete tasks if large)
- The data target as a whole

## Phase 2b: IXCLR* Expansion (Future)

Expand to the IXCLRDataProcess / IXCLRDataModule / IXCLRDataMethodDefinition / etc. surface used by the diagnostics repo (SOS). Same testing methodology. This phase is explicitly deferred.

## Project Structure

```
projects/dac-linux-hardening/
├── dac-linux-hardening.sln
├── src/
│   ├── CoreReader/                     # ELF core dump reader
│   │   ├── CoreReader.csproj
│   │   ├── ElfReader.cs                # ELF header/program header parsing
│   │   ├── CoreDumpReader.cs           # PT_NOTE parsing (threads, aux, files)
│   │   └── MemoryReader.cs             # Virtual address → file offset, ReadMemory
│   └── DacInterop/                     # DAC COM interface wrappers
│       ├── DacInterop.csproj
│       ├── DacLoader.cs                # Load libmscordaccore.so, call CLRDataCreateInstance
│       ├── DataTarget.cs               # ICLRDataTarget/2/3 + IXCLRDataTarget3 implementation
│       ├── ComHelpers.cs               # ComWrappers infrastructure, vtable building
│       └── Interfaces/                 # One file per interface version
│           ├── ISOSDacInterface.cs
│           ├── ISOSDacInterface2.cs
│           ├── ...
│           ├── ISOSDacInterface16.cs
│           ├── IXCLRDataProcess.cs
│           └── DacStructs.cs           # All Dacp* structs from sospriv.idl
├── tests/
│   └── DacTests/
│       ├── DacTests.csproj
│       ├── DacTestFixture.cs           # Shared fixture: loads dump, creates DAC, holds interfaces
│       ├── SmokeTests.cs               # Phase 1.6 smoke test
│       ├── ISOSDacInterfaceTests.cs    # Base interface function tests
│       ├── ISOSDacInterface2Tests.cs
│       ├── ...
│       └── ISOSDacInterface16Tests.cs
├── tools/
│   └── CrashApp/
│       ├── CrashApp.csproj
│       └── Program.cs
├── generate-coredump.sh                # Script to produce test coredump
└── run-tests.sh                        # Script to run tests with dump collection env vars
```

## Key Design Decisions

1. **No ClrMD dependency** — everything is standalone. ClrMD is research reference only.
2. **ComWrappers + IDynamicInterfaceCastable** — modern COM interop, minimal unsafe.
3. **Giant lock in core reader** — simple thread safety, good enough for testing.
4. **Full dumps only** — `DOTNET_DbgMiniDumpType=4`, always.
5. **Dumps are preserved** — `./tmp/dac/` is never cleaned. Each crash dump is referenced in test comments.
6. **One function at a time in the loop** — focused, incremental progress with commits between functions.
7. **Locally built runtime** — the coredump is generated by and the DAC loaded from `d:\work\runtime` build artifacts.

## Data Structures

The DAC uses many `Dacp*Data` structs (defined in `dacprivate.h` / `sospriv.idl`). These must be defined in C# with matching layout. Key ones include:
- DacpThreadStoreData, DacpThreadData
- DacpAppDomainStoreData, DacpAppDomainData
- DacpAssemblyData, DacpModuleData
- DacpMethodDescData, DacpCodeHeaderData
- DacpMethodTableData, DacpMethodTableFieldData, DacpFieldDescData
- DacpObjectData
- DacpGcHeapData, DacpGcHeapDetails, DacpHeapSegmentData
- DacpSyncBlockData, DacpSyncBlockCleanupData
- DacpOomData, DacpGcHeapAnalyzeData
- DacpWorkRequestData, DacpThreadpoolData
- DacpRCWData, DacpCCWData, DacpCOMInterfacePointerData
- DacpExceptionObjectData
- DacpGCInterestingInfoData
- DacpTieredVersionData, DacpReJitData2
- DacpMethodTableCollectibleData
- DacpProfilerILData
- DacpGenerationData
- DacpUsefulGlobalsData, DacpAllocData, DacpGenerationAllocData
- DacpJitManagerInfo, DacpJitCodeHeapInfo
- SOSMethodData

Get the exact layouts from `d:\work\runtime\src\coreclr\inc\dacprivate.h`. The struct layouts must match **exactly** (field order, sizes, padding). Use `[StructLayout(LayoutKind.Sequential)]` and verify sizes against the native definitions.  If something looks off, compare it to the ClrMD version which is likely correct, but start from a clean implementation.
