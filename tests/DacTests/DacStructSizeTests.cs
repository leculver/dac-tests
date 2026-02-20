using System.Runtime.InteropServices;
using DacInterop;
using Xunit;

namespace DacTests;

/// <summary>
/// Validates that all DacStructs have the correct size, matching the
/// static_asserts in runtime/src/coreclr/inc/dacprivate.h.
/// </summary>
public unsafe class DacStructSizeTests
{
    // ---- Sizes verified by static_assert in dacprivate.h ----

    [Fact] public void DacpObjectData_Size() => Assert.Equal(0x60, sizeof(DacpObjectData));
    [Fact] public void DacpExceptionObjectData_Size() => Assert.Equal(0x38, sizeof(DacpExceptionObjectData));
    [Fact] public void DacpUsefulGlobalsData_Size() => Assert.Equal(0x28, sizeof(DacpUsefulGlobalsData));
    [Fact] public void DacpFieldDescData_Size() => Assert.Equal(0x40, sizeof(DacpFieldDescData));
    [Fact] public void DacpMethodTableFieldData_Size() => Assert.Equal(0x18, sizeof(DacpMethodTableFieldData));
    [Fact] public void DacpMethodTableCollectibleData_Size() => Assert.Equal(0x10, sizeof(DacpMethodTableCollectibleData));
    [Fact] public void DacpMethodTableTransparencyData_Size() => Assert.Equal(0x0C, sizeof(DacpMethodTableTransparencyData));
    [Fact] public void DacpDomainLocalModuleData_Size() => Assert.Equal(0x30, sizeof(DacpDomainLocalModuleData));
    [Fact] public void DacpThreadLocalModuleData_Size() => Assert.Equal(0x30, sizeof(DacpThreadLocalModuleData));
    [Fact] public void DacpModuleData_Size() => Assert.Equal(0xA0, sizeof(DacpModuleData));
    [Fact] public void DacpMethodTableData_Size() => Assert.Equal(0x48, sizeof(DacpMethodTableData));
    [Fact] public void DacpThreadStoreData_Size() => Assert.Equal(0x38, sizeof(DacpThreadStoreData));
    [Fact] public void DacpAppDomainStoreData_Size() => Assert.Equal(0x18, sizeof(DacpAppDomainStoreData));
    [Fact] public void DacpCOMInterfacePointerData_Size() => Assert.Equal(0x18, sizeof(DacpCOMInterfacePointerData));
    [Fact] public void DacpRCWData_Size() => Assert.Equal(0x58, sizeof(DacpRCWData));
    [Fact] public void DacpCCWData_Size() => Assert.Equal(0x48, sizeof(DacpCCWData));
    [Fact] public void DacpAppDomainData_Size() => Assert.Equal(0x48, sizeof(DacpAppDomainData));
    [Fact] public void DacpAssemblyData_Size() => Assert.Equal(0x40, sizeof(DacpAssemblyData));
    [Fact] public void DacpThreadData_Size() => Assert.Equal(0x68, sizeof(DacpThreadData));
    [Fact] public void DacpMethodDescData_Size() => Assert.Equal(0x98, sizeof(DacpMethodDescData));
    [Fact] public void DacpCodeHeaderData_Size() => Assert.Equal(0x38, sizeof(DacpCodeHeaderData));
    [Fact] public void DacpThreadpoolData_Size() => Assert.Equal(0x58, sizeof(DacpThreadpoolData));
    [Fact] public void DacpWorkRequestData_Size() => Assert.Equal(0x18, sizeof(DacpWorkRequestData));
    [Fact] public void DacpGenerationData_Size() => Assert.Equal(0x20, sizeof(DacpGenerationData));
    [Fact] public void DacpAllocData_Size() => Assert.Equal(0x10, sizeof(DacpAllocData));
    [Fact] public void DacpGenerationAllocData_Size() => Assert.Equal(0x40, sizeof(DacpGenerationAllocData));
    [Fact] public void DacpGcHeapDetails_Size() => Assert.Equal(0x120, sizeof(DacpGcHeapDetails));
    [Fact] public void DacpGcHeapData_Size() => Assert.Equal(0x10, sizeof(DacpGcHeapData));
    [Fact] public void DacpHeapSegmentData_Size() => Assert.Equal(0x58, sizeof(DacpHeapSegmentData));
    [Fact] public void DacpOomData_Size() => Assert.Equal(0x38, sizeof(DacpOomData));
    [Fact] public void DacpGcHeapAnalyzeData_Size() => Assert.Equal(0x20, sizeof(DacpGcHeapAnalyzeData));
    [Fact] public void DacpSyncBlockData_Size() => Assert.Equal(0x48, sizeof(DacpSyncBlockData));
    [Fact] public void DacpSyncBlockCleanupData_Size() => Assert.Equal(0x28, sizeof(DacpSyncBlockCleanupData));
    [Fact] public void DACEHInfo_Size() => Assert.Equal(0x58, sizeof(DACEHInfo));
    [Fact] public void DacpGetModuleAddress_Size() => Assert.Equal(0x08, sizeof(DacpGetModuleAddress));
    [Fact] public void DacpFrameData_Size() => Assert.Equal(0x08, sizeof(DacpFrameData));
    [Fact] public void DacpJitCodeHeapInfo_Size() => Assert.Equal(0x18, sizeof(DacpJitCodeHeapInfo));
    [Fact] public void DacpJitManagerInfo_Size() => Assert.Equal(0x18, sizeof(DacpJitManagerInfo));
    [Fact] public void DacpHillClimbingLogEntry_Size() => Assert.Equal(0x18, sizeof(DacpHillClimbingLogEntry));
    [Fact] public void DacpMethodDescTransparencyData_Size() => Assert.Equal(0x0C, sizeof(DacpMethodDescTransparencyData));

    // ---- Structs without static_assert — verify reasonable sizes ----

    [Fact] public void DacpReJitData_Size() => Assert.Equal(24, sizeof(DacpReJitData));
    [Fact] public void DacpReJitData2_Size() => Assert.Equal(24, sizeof(DacpReJitData2));
    [Fact] public void DacpTieredVersionData_Size() => Assert.Equal(24, sizeof(DacpTieredVersionData));
    [Fact] public void DacpProfilerILData_Size() => Assert.Equal(24, sizeof(DacpProfilerILData));
}
