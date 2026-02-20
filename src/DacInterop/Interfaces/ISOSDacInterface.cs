using System.Runtime.InteropServices;

namespace DacInterop;

/// <summary>
/// Managed wrapper for the native ISOSDacInterface COM interface.
/// This is the primary SOS diagnostic interface providing access to runtime
/// data structures (threads, domains, modules, GC, etc.).
///
/// UUID: 436f00f2-b42a-4b9f-870c-e73db66ae930
/// Defined in: runtime/src/coreclr/inc/sospriv.idl
/// </summary>
public sealed unsafe class SosDac : NativeComObject
{
    public static readonly Guid IID = new("436f00f2-b42a-4b9f-870c-e73db66ae930");

    public SosDac(IntPtr pUnknown) : base(pUnknown) { }

    private ref readonly ISOSDacInterfaceVTable VT
        => ref *(ISOSDacInterfaceVTable*)VTable;

    // ========================================================================
    // ThreadStore
    // ========================================================================

    public HResult GetThreadStoreData(out DacpThreadStoreData data)
    {
        fixed (DacpThreadStoreData* p = &data)
            return VT.GetThreadStoreData(Self, p);
    }

    // ========================================================================
    // AppDomains
    // ========================================================================

    public HResult GetAppDomainStoreData(out DacpAppDomainStoreData data)
    {
        fixed (DacpAppDomainStoreData* p = &data)
            return VT.GetAppDomainStoreData(Self, p);
    }

    public HResult GetAppDomainList(Span<ulong> values, out uint needed)
    {
        fixed (ulong* pValues = values)
        fixed (uint* pNeeded = &needed)
            return VT.GetAppDomainList(Self, (uint)values.Length, pValues, pNeeded);
    }

    public HResult GetAppDomainData(ulong addr, out DacpAppDomainData data)
    {
        fixed (DacpAppDomainData* p = &data)
            return VT.GetAppDomainData(Self, addr, p);
    }

    public HResult GetAppDomainName(ulong addr, Span<char> name, out uint needed)
    {
        fixed (char* pName = name)
        fixed (uint* pNeeded = &needed)
            return VT.GetAppDomainName(Self, addr, (uint)name.Length, pName, pNeeded);
    }

    public HResult GetDomainFromContext(ulong context, out ulong domain)
    {
        fixed (ulong* p = &domain)
            return VT.GetDomainFromContext(Self, context, p);
    }

    // ========================================================================
    // Assemblies
    // ========================================================================

    public HResult GetAssemblyList(ulong appDomain, Span<ulong> values, out int needed)
    {
        fixed (ulong* pValues = values)
        fixed (int* pNeeded = &needed)
            return VT.GetAssemblyList(Self, appDomain, values.Length, pValues, pNeeded);
    }

    public HResult GetAssemblyData(ulong baseDomainPtr, ulong assembly, out DacpAssemblyData data)
    {
        fixed (DacpAssemblyData* p = &data)
            return VT.GetAssemblyData(Self, baseDomainPtr, assembly, p);
    }

    public HResult GetAssemblyName(ulong assembly, Span<char> name, out uint needed)
    {
        fixed (char* pName = name)
        fixed (uint* pNeeded = &needed)
            return VT.GetAssemblyName(Self, assembly, (uint)name.Length, pName, pNeeded);
    }

    // ========================================================================
    // Modules
    // ========================================================================

    public HResult GetModule(ulong addr, out IntPtr mod)
    {
        fixed (IntPtr* p = &mod)
            return VT.GetModule(Self, addr, p);
    }

    public HResult GetModuleData(ulong moduleAddr, out DacpModuleData data)
    {
        fixed (DacpModuleData* p = &data)
            return VT.GetModuleData(Self, moduleAddr, p);
    }

    public HResult TraverseModuleMap(int mmt, ulong moduleAddr, IntPtr callback, IntPtr token)
        => VT.TraverseModuleMap(Self, mmt, moduleAddr, callback, token);

    public HResult GetAssemblyModuleList(ulong assembly, Span<ulong> modules, out uint needed)
    {
        fixed (ulong* pModules = modules)
        fixed (uint* pNeeded = &needed)
            return VT.GetAssemblyModuleList(Self, assembly, (uint)modules.Length, pModules, pNeeded);
    }

    public HResult GetILForModule(ulong moduleAddr, uint rva, out ulong il)
    {
        fixed (ulong* p = &il)
            return VT.GetILForModule(Self, moduleAddr, rva, p);
    }

    // ========================================================================
    // Threads
    // ========================================================================

    public HResult GetThreadData(ulong thread, out DacpThreadData data)
    {
        fixed (DacpThreadData* p = &data)
            return VT.GetThreadData(Self, thread, p);
    }

    public HResult GetThreadFromThinlockID(uint thinLockId, out ulong thread)
    {
        fixed (ulong* p = &thread)
            return VT.GetThreadFromThinlockID(Self, thinLockId, p);
    }

    public HResult GetStackLimits(ulong threadPtr, out ulong lower, out ulong upper, out ulong fp)
    {
        fixed (ulong* pLower = &lower)
        fixed (ulong* pUpper = &upper)
        fixed (ulong* pFp = &fp)
            return VT.GetStackLimits(Self, threadPtr, pLower, pUpper, pFp);
    }

    // ========================================================================
    // MethodDescs
    // ========================================================================

    public HResult GetMethodDescData(ulong methodDesc, ulong ip, out DacpMethodDescData data)
    {
        fixed (DacpMethodDescData* p = &data)
            return VT.GetMethodDescData(Self, methodDesc, ip, p, 0, null, null);
    }

    public HResult GetMethodDescData(ulong methodDesc, ulong ip, out DacpMethodDescData data,
        Span<DacpReJitData> rejitData, out uint neededRejitData)
    {
        fixed (DacpMethodDescData* pData = &data)
        fixed (DacpReJitData* pRejit = rejitData)
        fixed (uint* pNeeded = &neededRejitData)
            return VT.GetMethodDescData(Self, methodDesc, ip, pData, (uint)rejitData.Length, pRejit, pNeeded);
    }

    public HResult GetMethodDescPtrFromIP(ulong ip, out ulong methodDesc)
    {
        fixed (ulong* p = &methodDesc)
            return VT.GetMethodDescPtrFromIP(Self, ip, p);
    }

    public HResult GetMethodDescName(ulong methodDesc, Span<char> name, out uint needed)
    {
        fixed (char* pName = name)
        fixed (uint* pNeeded = &needed)
            return VT.GetMethodDescName(Self, methodDesc, (uint)name.Length, pName, pNeeded);
    }

    public HResult GetMethodDescPtrFromFrame(ulong frameAddr, out ulong methodDesc)
    {
        fixed (ulong* p = &methodDesc)
            return VT.GetMethodDescPtrFromFrame(Self, frameAddr, p);
    }

    public HResult GetMethodDescFromToken(ulong moduleAddr, uint token, out ulong methodDesc)
    {
        fixed (ulong* p = &methodDesc)
            return VT.GetMethodDescFromToken(Self, moduleAddr, token, p);
    }

    public HResult GetMethodDescTransparencyData(ulong methodDesc, out DacpMethodDescTransparencyData data)
    {
        fixed (DacpMethodDescTransparencyData* p = &data)
            return VT.GetMethodDescTransparencyData(Self, methodDesc, p);
    }

    // ========================================================================
    // JIT Data
    // ========================================================================

    public HResult GetCodeHeaderData(ulong ip, out DacpCodeHeaderData data)
    {
        fixed (DacpCodeHeaderData* p = &data)
            return VT.GetCodeHeaderData(Self, ip, p);
    }

    public HResult GetJitManagerList(Span<DacpJitManagerInfo> managers, out uint needed)
    {
        fixed (DacpJitManagerInfo* pManagers = managers)
        fixed (uint* pNeeded = &needed)
            return VT.GetJitManagerList(Self, (uint)managers.Length, pManagers, pNeeded);
    }

    public HResult GetJitHelperFunctionName(ulong ip, Span<byte> name, out uint needed)
    {
        fixed (byte* pName = name)
        fixed (uint* pNeeded = &needed)
            return VT.GetJitHelperFunctionName(Self, ip, (uint)name.Length, pName, pNeeded);
    }

    public HResult GetJumpThunkTarget(void* ctx, out ulong targetIP, out ulong targetMD)
    {
        fixed (ulong* pIP = &targetIP)
        fixed (ulong* pMD = &targetMD)
            return VT.GetJumpThunkTarget(Self, ctx, pIP, pMD);
    }

    // ========================================================================
    // ThreadPool
    // ========================================================================

    public HResult GetThreadpoolData(out DacpThreadpoolData data)
    {
        fixed (DacpThreadpoolData* p = &data)
            return VT.GetThreadpoolData(Self, p);
    }

    public HResult GetWorkRequestData(ulong addr, out DacpWorkRequestData data)
    {
        fixed (DacpWorkRequestData* p = &data)
            return VT.GetWorkRequestData(Self, addr, p);
    }

    public HResult GetHillClimbingLogEntry(ulong addr, out DacpHillClimbingLogEntry data)
    {
        fixed (DacpHillClimbingLogEntry* p = &data)
            return VT.GetHillClimbingLogEntry(Self, addr, p);
    }

    // ========================================================================
    // Objects
    // ========================================================================

    public HResult GetObjectData(ulong objAddr, out DacpObjectData data)
    {
        fixed (DacpObjectData* p = &data)
            return VT.GetObjectData(Self, objAddr, p);
    }

    public HResult GetObjectStringData(ulong obj, Span<char> stringData, out uint needed)
    {
        fixed (char* pStr = stringData)
        fixed (uint* pNeeded = &needed)
            return VT.GetObjectStringData(Self, obj, (uint)stringData.Length, pStr, pNeeded);
    }

    public HResult GetObjectClassName(ulong obj, Span<char> className, out uint needed)
    {
        fixed (char* pName = className)
        fixed (uint* pNeeded = &needed)
            return VT.GetObjectClassName(Self, obj, (uint)className.Length, pName, pNeeded);
    }

    // ========================================================================
    // MethodTable
    // ========================================================================

    public HResult GetMethodTableName(ulong mt, Span<char> name, out uint needed)
    {
        fixed (char* pName = name)
        fixed (uint* pNeeded = &needed)
            return VT.GetMethodTableName(Self, mt, (uint)name.Length, pName, pNeeded);
    }

    public HResult GetMethodTableData(ulong mt, out DacpMethodTableData data)
    {
        fixed (DacpMethodTableData* p = &data)
            return VT.GetMethodTableData(Self, mt, p);
    }

    public HResult GetMethodTableSlot(ulong mt, uint slot, out ulong value)
    {
        fixed (ulong* p = &value)
            return VT.GetMethodTableSlot(Self, mt, slot, p);
    }

    public HResult GetMethodTableFieldData(ulong mt, out DacpMethodTableFieldData data)
    {
        fixed (DacpMethodTableFieldData* p = &data)
            return VT.GetMethodTableFieldData(Self, mt, p);
    }

    public HResult GetMethodTableTransparencyData(ulong mt, out DacpMethodTableTransparencyData data)
    {
        fixed (DacpMethodTableTransparencyData* p = &data)
            return VT.GetMethodTableTransparencyData(Self, mt, p);
    }

    // ========================================================================
    // EEClass
    // ========================================================================

    public HResult GetMethodTableForEEClass(ulong eeClass, out ulong value)
    {
        fixed (ulong* p = &value)
            return VT.GetMethodTableForEEClass(Self, eeClass, p);
    }

    // ========================================================================
    // FieldDesc
    // ========================================================================

    public HResult GetFieldDescData(ulong fieldDesc, out DacpFieldDescData data)
    {
        fixed (DacpFieldDescData* p = &data)
            return VT.GetFieldDescData(Self, fieldDesc, p);
    }

    // ========================================================================
    // Frames
    // ========================================================================

    public HResult GetFrameName(ulong vtable, Span<char> name, out uint needed)
    {
        fixed (char* pName = name)
        fixed (uint* pNeeded = &needed)
            return VT.GetFrameName(Self, vtable, (uint)name.Length, pName, pNeeded);
    }

    // ========================================================================
    // PEFiles
    // ========================================================================

    public HResult GetPEFileBase(ulong addr, out ulong fileBase)
    {
        fixed (ulong* p = &fileBase)
            return VT.GetPEFileBase(Self, addr, p);
    }

    public HResult GetPEFileName(ulong addr, Span<char> name, out uint needed)
    {
        fixed (char* pName = name)
        fixed (uint* pNeeded = &needed)
            return VT.GetPEFileName(Self, addr, (uint)name.Length, pName, pNeeded);
    }

    // ========================================================================
    // GC
    // ========================================================================

    public HResult GetGCHeapData(out DacpGcHeapData data)
    {
        fixed (DacpGcHeapData* p = &data)
            return VT.GetGCHeapData(Self, p);
    }

    public HResult GetGCHeapList(Span<ulong> heaps, out uint needed)
    {
        fixed (ulong* pHeaps = heaps)
        fixed (uint* pNeeded = &needed)
            return VT.GetGCHeapList(Self, (uint)heaps.Length, pHeaps, pNeeded);
    }

    public HResult GetGCHeapDetails(ulong heap, out DacpGcHeapDetails details)
    {
        fixed (DacpGcHeapDetails* p = &details)
            return VT.GetGCHeapDetails(Self, heap, p);
    }

    public HResult GetGCHeapStaticData(out DacpGcHeapDetails data)
    {
        fixed (DacpGcHeapDetails* p = &data)
            return VT.GetGCHeapStaticData(Self, p);
    }

    public HResult GetHeapSegmentData(ulong seg, out DacpHeapSegmentData data)
    {
        fixed (DacpHeapSegmentData* p = &data)
            return VT.GetHeapSegmentData(Self, seg, p);
    }

    public HResult GetOOMData(ulong oomAddr, out DacpOomData data)
    {
        fixed (DacpOomData* p = &data)
            return VT.GetOOMData(Self, oomAddr, p);
    }

    public HResult GetOOMStaticData(out DacpOomData data)
    {
        fixed (DacpOomData* p = &data)
            return VT.GetOOMStaticData(Self, p);
    }

    public HResult GetHeapAnalyzeData(ulong addr, out DacpGcHeapAnalyzeData data)
    {
        fixed (DacpGcHeapAnalyzeData* p = &data)
            return VT.GetHeapAnalyzeData(Self, addr, p);
    }

    public HResult GetHeapAnalyzeStaticData(out DacpGcHeapAnalyzeData data)
    {
        fixed (DacpGcHeapAnalyzeData* p = &data)
            return VT.GetHeapAnalyzeStaticData(Self, p);
    }

    // ========================================================================
    // DomainLocal
    // ========================================================================

    public HResult GetDomainLocalModuleData(ulong addr, out DacpDomainLocalModuleData data)
    {
        fixed (DacpDomainLocalModuleData* p = &data)
            return VT.GetDomainLocalModuleData(Self, addr, p);
    }

    public HResult GetDomainLocalModuleDataFromAppDomain(ulong appDomainAddr, int moduleID, out DacpDomainLocalModuleData data)
    {
        fixed (DacpDomainLocalModuleData* p = &data)
            return VT.GetDomainLocalModuleDataFromAppDomain(Self, appDomainAddr, moduleID, p);
    }

    public HResult GetDomainLocalModuleDataFromModule(ulong moduleAddr, out DacpDomainLocalModuleData data)
    {
        fixed (DacpDomainLocalModuleData* p = &data)
            return VT.GetDomainLocalModuleDataFromModule(Self, moduleAddr, p);
    }

    // ========================================================================
    // ThreadLocal
    // ========================================================================

    public HResult GetThreadLocalModuleData(ulong thread, uint index, out DacpThreadLocalModuleData data)
    {
        fixed (DacpThreadLocalModuleData* p = &data)
            return VT.GetThreadLocalModuleData(Self, thread, index, p);
    }

    // ========================================================================
    // SyncBlock
    // ========================================================================

    public HResult GetSyncBlockData(uint number, out DacpSyncBlockData data)
    {
        fixed (DacpSyncBlockData* p = &data)
            return VT.GetSyncBlockData(Self, number, p);
    }

    public HResult GetSyncBlockCleanupData(ulong addr, out DacpSyncBlockCleanupData data)
    {
        fixed (DacpSyncBlockCleanupData* p = &data)
            return VT.GetSyncBlockCleanupData(Self, addr, p);
    }

    // ========================================================================
    // Handles
    // ========================================================================

    public HResult GetHandleEnum(out IntPtr handleEnum)
    {
        fixed (IntPtr* p = &handleEnum)
            return VT.GetHandleEnum(Self, p);
    }

    public HResult GetHandleEnumForTypes(ReadOnlySpan<uint> types, out IntPtr handleEnum)
    {
        fixed (uint* pTypes = types)
        fixed (IntPtr* p = &handleEnum)
            return VT.GetHandleEnumForTypes(Self, pTypes, (uint)types.Length, p);
    }

    public HResult GetHandleEnumForGC(uint gen, out IntPtr handleEnum)
    {
        fixed (IntPtr* p = &handleEnum)
            return VT.GetHandleEnumForGC(Self, gen, p);
    }

    // ========================================================================
    // EH
    // ========================================================================

    public HResult TraverseEHInfo(ulong ip, IntPtr callback, IntPtr token)
        => VT.TraverseEHInfo(Self, ip, callback, token);

    public HResult GetNestedExceptionData(ulong exception, out ulong exceptionObject, out ulong nextNestedException)
    {
        fixed (ulong* pObj = &exceptionObject)
        fixed (ulong* pNext = &nextNestedException)
            return VT.GetNestedExceptionData(Self, exception, pObj, pNext);
    }

    // ========================================================================
    // StressLog
    // ========================================================================

    public HResult GetStressLogAddress(out ulong stressLog)
    {
        fixed (ulong* p = &stressLog)
            return VT.GetStressLogAddress(Self, p);
    }

    // ========================================================================
    // Heaps
    // ========================================================================

    public HResult TraverseLoaderHeap(ulong loaderHeapAddr, IntPtr callback)
        => VT.TraverseLoaderHeap(Self, loaderHeapAddr, callback);

    public HResult GetCodeHeapList(ulong jitManager, Span<DacpJitCodeHeapInfo> codeHeaps, out uint needed)
    {
        fixed (DacpJitCodeHeapInfo* pHeaps = codeHeaps)
        fixed (uint* pNeeded = &needed)
            return VT.GetCodeHeapList(Self, jitManager, (uint)codeHeaps.Length, pHeaps, pNeeded);
    }

    public HResult TraverseVirtCallStubHeap(ulong appDomain, int heapType, IntPtr callback)
        => VT.TraverseVirtCallStubHeap(Self, appDomain, heapType, callback);

    // ========================================================================
    // Other
    // ========================================================================

    public HResult GetUsefulGlobals(out DacpUsefulGlobalsData data)
    {
        fixed (DacpUsefulGlobalsData* p = &data)
            return VT.GetUsefulGlobals(Self, p);
    }

    public HResult GetClrWatsonBuckets(ulong thread, void* pGenericModeBlock)
        => VT.GetClrWatsonBuckets(Self, thread, pGenericModeBlock);

    public HResult GetTLSIndex(out uint index)
    {
        fixed (uint* p = &index)
            return VT.GetTLSIndex(Self, p);
    }

    public HResult GetDacModuleHandle(out IntPtr handle)
    {
        fixed (IntPtr* p = &handle)
            return VT.GetDacModuleHandle(Self, p);
    }

    // ========================================================================
    // COM Interop (RCW/CCW)
    // ========================================================================

    public HResult GetRCWData(ulong addr, out DacpRCWData data)
    {
        fixed (DacpRCWData* p = &data)
            return VT.GetRCWData(Self, addr, p);
    }

    public HResult GetRCWInterfaces(ulong rcw, Span<DacpCOMInterfacePointerData> interfaces, out uint needed)
    {
        fixed (DacpCOMInterfacePointerData* pIf = interfaces)
        fixed (uint* pNeeded = &needed)
            return VT.GetRCWInterfaces(Self, rcw, (uint)interfaces.Length, pIf, pNeeded);
    }

    public HResult GetCCWData(ulong ccw, out DacpCCWData data)
    {
        fixed (DacpCCWData* p = &data)
            return VT.GetCCWData(Self, ccw, p);
    }

    public HResult GetCCWInterfaces(ulong ccw, Span<DacpCOMInterfacePointerData> interfaces, out uint needed)
    {
        fixed (DacpCOMInterfacePointerData* pIf = interfaces)
        fixed (uint* pNeeded = &needed)
            return VT.GetCCWInterfaces(Self, ccw, (uint)interfaces.Length, pIf, pNeeded);
    }

    public HResult TraverseRCWCleanupList(ulong cleanupListPtr, IntPtr callback, IntPtr token)
        => VT.TraverseRCWCleanupList(Self, cleanupListPtr, callback, token);

    // ========================================================================
    // GC Reference Functions
    // ========================================================================

    public HResult GetStackReferences(uint osThreadID, out IntPtr enumRef)
    {
        fixed (IntPtr* p = &enumRef)
            return VT.GetStackReferences(Self, osThreadID, p);
    }

    public HResult GetRegisterName(int regName, Span<char> buffer, out uint needed)
    {
        fixed (char* pBuf = buffer)
        fixed (uint* pNeeded = &needed)
            return VT.GetRegisterName(Self, regName, (uint)buffer.Length, pBuf, pNeeded);
    }

    public HResult GetThreadAllocData(ulong thread, out DacpAllocData data)
    {
        fixed (DacpAllocData* p = &data)
            return VT.GetThreadAllocData(Self, thread, p);
    }

    public HResult GetHeapAllocData(Span<DacpGenerationAllocData> data, out uint needed)
    {
        fixed (DacpGenerationAllocData* pData = data)
        fixed (uint* pNeeded = &needed)
            return VT.GetHeapAllocData(Self, (uint)data.Length, pData, pNeeded);
    }

    // ========================================================================
    // BindingDisplay plugin
    // ========================================================================

    public HResult GetFailedAssemblyList(ulong appDomain, Span<ulong> values, out uint needed)
    {
        fixed (ulong* pValues = values)
        fixed (uint* pNeeded = &needed)
            return VT.GetFailedAssemblyList(Self, appDomain, values.Length, pValues, pNeeded);
    }

    public HResult GetPrivateBinPaths(ulong appDomain, Span<char> paths, out uint needed)
    {
        fixed (char* pPaths = paths)
        fixed (uint* pNeeded = &needed)
            return VT.GetPrivateBinPaths(Self, appDomain, paths.Length, pPaths, pNeeded);
    }

    public HResult GetAssemblyLocation(ulong assembly, Span<char> location, out uint needed)
    {
        fixed (char* pLoc = location)
        fixed (uint* pNeeded = &needed)
            return VT.GetAssemblyLocation(Self, assembly, location.Length, pLoc, pNeeded);
    }

    public HResult GetAppDomainConfigFile(ulong appDomain, Span<char> configFile, out uint needed)
    {
        fixed (char* pCfg = configFile)
        fixed (uint* pNeeded = &needed)
            return VT.GetAppDomainConfigFile(Self, appDomain, configFile.Length, pCfg, pNeeded);
    }

    public HResult GetApplicationBase(ulong appDomain, Span<char> basePath, out uint needed)
    {
        fixed (char* pBase = basePath)
        fixed (uint* pNeeded = &needed)
            return VT.GetApplicationBase(Self, appDomain, basePath.Length, pBase, pNeeded);
    }

    public HResult GetFailedAssemblyData(ulong assembly, out uint context, out int result)
    {
        fixed (uint* pCtx = &context)
        fixed (int* pResult = &result)
            return VT.GetFailedAssemblyData(Self, assembly, pCtx, pResult);
    }

    public HResult GetFailedAssemblyLocation(ulong assembly, Span<char> location, out uint needed)
    {
        fixed (char* pLoc = location)
        fixed (uint* pNeeded = &needed)
            return VT.GetFailedAssemblyLocation(Self, assembly, (uint)location.Length, pLoc, pNeeded);
    }

    public HResult GetFailedAssemblyDisplayName(ulong assembly, Span<char> name, out uint needed)
    {
        fixed (char* pName = name)
        fixed (uint* pNeeded = &needed)
            return VT.GetFailedAssemblyDisplayName(Self, assembly, (uint)name.Length, pName, pNeeded);
    }
}

/// <summary>
/// VTable layout for ISOSDacInterface (slots after IUnknown).
/// Method order must match sospriv.idl exactly — 88 methods total.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly unsafe struct ISOSDacInterfaceVTable
{
    // Slot 3: ThreadStore
    public readonly delegate* unmanaged[Stdcall]<IntPtr, DacpThreadStoreData*, int> GetThreadStoreData;

    // Slot 4-8: AppDomains
    public readonly delegate* unmanaged[Stdcall]<IntPtr, DacpAppDomainStoreData*, int> GetAppDomainStoreData;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, uint, ulong*, uint*, int> GetAppDomainList;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, DacpAppDomainData*, int> GetAppDomainData;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, uint, char*, uint*, int> GetAppDomainName;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, ulong*, int> GetDomainFromContext;

    // Slot 9-11: Assemblies
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, int, ulong*, int*, int> GetAssemblyList;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, ulong, DacpAssemblyData*, int> GetAssemblyData;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, uint, char*, uint*, int> GetAssemblyName;

    // Slot 12-16: Modules
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, IntPtr*, int> GetModule;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, DacpModuleData*, int> GetModuleData;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, int, ulong, IntPtr, IntPtr, int> TraverseModuleMap;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, uint, ulong*, uint*, int> GetAssemblyModuleList;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, uint, ulong*, int> GetILForModule;

    // Slot 17-19: Threads
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, DacpThreadData*, int> GetThreadData;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, uint, ulong*, int> GetThreadFromThinlockID;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, ulong*, ulong*, ulong*, int> GetStackLimits;

    // Slot 20-25: MethodDescs
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, ulong, DacpMethodDescData*, uint, DacpReJitData*, uint*, int> GetMethodDescData;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, ulong*, int> GetMethodDescPtrFromIP;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, uint, char*, uint*, int> GetMethodDescName;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, ulong*, int> GetMethodDescPtrFromFrame;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, uint, ulong*, int> GetMethodDescFromToken;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, DacpMethodDescTransparencyData*, int> GetMethodDescTransparencyData;

    // Slot 26-29: JIT Data
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, DacpCodeHeaderData*, int> GetCodeHeaderData;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, uint, DacpJitManagerInfo*, uint*, int> GetJitManagerList;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, uint, byte*, uint*, int> GetJitHelperFunctionName;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, void*, ulong*, ulong*, int> GetJumpThunkTarget;

    // Slot 30-32: ThreadPool
    public readonly delegate* unmanaged[Stdcall]<IntPtr, DacpThreadpoolData*, int> GetThreadpoolData;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, DacpWorkRequestData*, int> GetWorkRequestData;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, DacpHillClimbingLogEntry*, int> GetHillClimbingLogEntry;

    // Slot 33-35: Objects
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, DacpObjectData*, int> GetObjectData;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, uint, char*, uint*, int> GetObjectStringData;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, uint, char*, uint*, int> GetObjectClassName;

    // Slot 36-40: MethodTable
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, uint, char*, uint*, int> GetMethodTableName;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, DacpMethodTableData*, int> GetMethodTableData;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, uint, ulong*, int> GetMethodTableSlot;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, DacpMethodTableFieldData*, int> GetMethodTableFieldData;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, DacpMethodTableTransparencyData*, int> GetMethodTableTransparencyData;

    // Slot 41: EEClass
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, ulong*, int> GetMethodTableForEEClass;

    // Slot 42: FieldDesc
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, DacpFieldDescData*, int> GetFieldDescData;

    // Slot 43: Frames
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, uint, char*, uint*, int> GetFrameName;

    // Slot 44-45: PEFiles
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, ulong*, int> GetPEFileBase;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, uint, char*, uint*, int> GetPEFileName;

    // Slot 46-54: GC
    public readonly delegate* unmanaged[Stdcall]<IntPtr, DacpGcHeapData*, int> GetGCHeapData;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, uint, ulong*, uint*, int> GetGCHeapList;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, DacpGcHeapDetails*, int> GetGCHeapDetails;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, DacpGcHeapDetails*, int> GetGCHeapStaticData;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, DacpHeapSegmentData*, int> GetHeapSegmentData;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, DacpOomData*, int> GetOOMData;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, DacpOomData*, int> GetOOMStaticData;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, DacpGcHeapAnalyzeData*, int> GetHeapAnalyzeData;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, DacpGcHeapAnalyzeData*, int> GetHeapAnalyzeStaticData;

    // Slot 55-57: DomainLocal
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, DacpDomainLocalModuleData*, int> GetDomainLocalModuleData;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, int, DacpDomainLocalModuleData*, int> GetDomainLocalModuleDataFromAppDomain;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, DacpDomainLocalModuleData*, int> GetDomainLocalModuleDataFromModule;

    // Slot 58: ThreadLocal
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, uint, DacpThreadLocalModuleData*, int> GetThreadLocalModuleData;

    // Slot 59-60: SyncBlock
    public readonly delegate* unmanaged[Stdcall]<IntPtr, uint, DacpSyncBlockData*, int> GetSyncBlockData;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, DacpSyncBlockCleanupData*, int> GetSyncBlockCleanupData;

    // Slot 61-63: Handles
    public readonly delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int> GetHandleEnum;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, uint*, uint, IntPtr*, int> GetHandleEnumForTypes;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int> GetHandleEnumForGC;

    // Slot 64-65: EH
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, IntPtr, IntPtr, int> TraverseEHInfo;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, ulong*, ulong*, int> GetNestedExceptionData;

    // Slot 66: StressLog
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong*, int> GetStressLogAddress;

    // Slot 67-69: Heaps
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, IntPtr, int> TraverseLoaderHeap;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, uint, DacpJitCodeHeapInfo*, uint*, int> GetCodeHeapList;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, int, IntPtr, int> TraverseVirtCallStubHeap;

    // Slot 70-73: Other
    public readonly delegate* unmanaged[Stdcall]<IntPtr, DacpUsefulGlobalsData*, int> GetUsefulGlobals;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, void*, int> GetClrWatsonBuckets;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, uint*, int> GetTLSIndex;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, IntPtr*, int> GetDacModuleHandle;

    // Slot 74-78: COM Interop (RCW/CCW)
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, DacpRCWData*, int> GetRCWData;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, uint, DacpCOMInterfacePointerData*, uint*, int> GetRCWInterfaces;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, DacpCCWData*, int> GetCCWData;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, uint, DacpCOMInterfacePointerData*, uint*, int> GetCCWInterfaces;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, IntPtr, IntPtr, int> TraverseRCWCleanupList;

    // Slot 79-80: GC Reference Functions
    public readonly delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int> GetStackReferences;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, int, uint, char*, uint*, int> GetRegisterName;

    // Slot 81-82: Alloc Data
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, DacpAllocData*, int> GetThreadAllocData;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, uint, DacpGenerationAllocData*, uint*, int> GetHeapAllocData;

    // Slot 83-90: BindingDisplay plugin
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, int, ulong*, uint*, int> GetFailedAssemblyList;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, int, char*, uint*, int> GetPrivateBinPaths;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, int, char*, uint*, int> GetAssemblyLocation;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, int, char*, uint*, int> GetAppDomainConfigFile;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, int, char*, uint*, int> GetApplicationBase;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, uint*, int*, int> GetFailedAssemblyData;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, uint, char*, uint*, int> GetFailedAssemblyLocation;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, uint, char*, uint*, int> GetFailedAssemblyDisplayName;
}
