using System.Runtime.InteropServices;

namespace DacInterop;

/// <summary>
/// Managed wrapper for the native IXCLRDataProcess COM interface.
/// This is the primary interface returned by CLRDataCreateInstance. We QueryInterface
/// it for ISOSDacInterface* to access diagnostic data.
///
/// UUID: 5c552ab6-fc09-4cb3-8e36-22fa03c798b7
/// Defined in: runtime/src/coreclr/inc/xclrdata.idl
/// </summary>
public sealed unsafe class ClrDataProcess : NativeComObject
{
    public static readonly Guid IID = new("5c552ab6-fc09-4cb3-8e36-22fa03c798b7");

    /// <summary>
    /// Wraps an existing IXCLRDataProcess COM pointer. Takes ownership (no AddRef).
    /// </summary>
    public ClrDataProcess(IntPtr pUnknown) : base(pUnknown)
    {
    }

    private ref readonly IXCLRDataProcessVTable VT
        => ref *(IXCLRDataProcessVTable*)VTable;

    /// <summary>
    /// Flushes any cached data for this process. All interface pointers obtained
    /// via QueryInterface on this object become invalid after this call.
    /// </summary>
    public HResult Flush()
        => VT.Flush(Self);

    /// <summary>
    /// Get the managed task running on the given OS thread ID.
    /// Returns a COM pointer to IXCLRDataTask (caller owns the reference).
    /// </summary>
    public HResult GetTaskByOSThreadID(uint osThreadId, out IntPtr task)
    {
        fixed (IntPtr* pTask = &task)
            return VT.GetTaskByOSThreadID(Self, osThreadId, pTask);
    }

    /// <summary>
    /// Sends a request to the DAC with optional input/output buffers.
    /// </summary>
    public HResult Request(uint reqCode, ReadOnlySpan<byte> input, Span<byte> output)
    {
        fixed (byte* pInput = input)
        fixed (byte* pOutput = output)
            return VT.Request(Self, reqCode, (uint)input.Length, pInput, (uint)output.Length, pOutput);
    }

    /// <summary>
    /// Look up method instances by native code address.
    /// </summary>
    public HResult StartEnumMethodInstancesByAddress(ulong address, IntPtr appDomain, out ulong handle)
    {
        fixed (ulong* pHandle = &handle)
            return VT.StartEnumMethodInstancesByAddress(Self, address, appDomain, pHandle);
    }

    public HResult EnumMethodInstanceByAddress(ref ulong handle, out IntPtr method)
    {
        fixed (ulong* pHandle = &handle)
        fixed (IntPtr* pMethod = &method)
            return VT.EnumMethodInstanceByAddress(Self, pHandle, pMethod);
    }

    public HResult EndEnumMethodInstancesByAddress(ulong handle)
        => VT.EndEnumMethodInstancesByAddress(Self, handle);
}

/// <summary>
/// VTable layout for IXCLRDataProcess (slots after IUnknown).
/// Method order must match xclrdata.idl exactly.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly unsafe struct IXCLRDataProcessVTable
{
    // Slot 3: Flush
    public readonly delegate* unmanaged[Stdcall]<IntPtr, int> Flush;

    // Slot 4-6: Task enumeration
    private readonly IntPtr _StartEnumTasks;
    private readonly IntPtr _EnumTask;
    private readonly IntPtr _EndEnumTasks;

    // Slot 7-8: Task lookup
    public readonly delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int> GetTaskByOSThreadID;
    private readonly IntPtr _GetTaskByUniqueID;

    // Slot 9-10: Flags and comparison
    private readonly IntPtr _GetFlags;
    private readonly IntPtr _IsSameObject;

    // Slot 11: Managed object
    private readonly IntPtr _GetManagedObject;

    // Slot 12-13: Execution state
    private readonly IntPtr _GetDesiredExecutionState;
    private readonly IntPtr _SetDesiredExecutionState;

    // Slot 14-15: Address and name lookup
    private readonly IntPtr _GetAddressType;
    private readonly IntPtr _GetRuntimeNameByAddress;

    // Slot 16-19: AppDomain enumeration
    private readonly IntPtr _StartEnumAppDomains;
    private readonly IntPtr _EnumAppDomain;
    private readonly IntPtr _EndEnumAppDomains;
    private readonly IntPtr _GetAppDomainByUniqueID;

    // Slot 20-22: Assembly enumeration
    private readonly IntPtr _StartEnumAssemblies;
    private readonly IntPtr _EnumAssembly;
    private readonly IntPtr _EndEnumAssemblies;

    // Slot 23-26: Module enumeration
    private readonly IntPtr _StartEnumModules;
    private readonly IntPtr _EnumModule;
    private readonly IntPtr _EndEnumModules;
    private readonly IntPtr _GetModuleByAddress;

    // Slot 27-29: Method instance enumeration by address
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, IntPtr, ulong*, int> StartEnumMethodInstancesByAddress;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong*, IntPtr*, int> EnumMethodInstanceByAddress;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, int> EndEnumMethodInstancesByAddress;

    // Slot 30: Data by address
    private readonly IntPtr _GetDataByAddress;

    // Slot 31-32: Exception state
    private readonly IntPtr _GetExceptionStateByExceptionRecord;
    private readonly IntPtr _TranslateExceptionRecordToNotification;

    // Slot 33: Request
    public readonly delegate* unmanaged[Stdcall]<IntPtr, uint, uint, byte*, uint, byte*, int> Request;

    // Slot 34: CreateMemoryValue
    private readonly IntPtr _CreateMemoryValue;

    // Slot 35-36: Notification control (all types/code)
    private readonly IntPtr _SetAllTypeNotifications;
    private readonly IntPtr _SetAllCodeNotifications;

    // Slot 37-40: Notification get/set
    private readonly IntPtr _GetTypeNotifications;
    private readonly IntPtr _SetTypeNotifications;
    private readonly IntPtr _GetCodeNotifications;
    private readonly IntPtr _SetCodeNotifications;

    // Slot 41-42: Other notification flags
    private readonly IntPtr _GetOtherNotificationFlags;
    private readonly IntPtr _SetOtherNotificationFlags;

    // Slot 43-45: Method definition enumeration by address
    private readonly IntPtr _StartEnumMethodDefinitionsByAddress;
    private readonly IntPtr _EnumMethodDefinitionByAddress;
    private readonly IntPtr _EndEnumMethodDefinitionsByAddress;

    // Slot 46-47: Stub following
    private readonly IntPtr _FollowStub;
    private readonly IntPtr _FollowStub2;

    // Slot 48: DumpNativeImage
    private readonly IntPtr _DumpNativeImage;
}
