using System.Runtime.InteropServices;

namespace DacInterop;

/// <summary>
/// Managed wrapper for the native ISOSDacInterface3 COM interface.
///
/// UUID: B08C5CDC-FD8A-49C5-AB38-5FEEF35235B4
/// Defined in: runtime/src/coreclr/inc/sospriv.idl
/// </summary>
public sealed unsafe class SosDac3 : NativeComObject
{
    public static readonly Guid IID = new("B08C5CDC-FD8A-49C5-AB38-5FEEF35235B4");

    public SosDac3(IntPtr pUnknown) : base(pUnknown) { }

    private ref readonly ISOSDacInterface3VTable VT
        => ref *(ISOSDacInterface3VTable*)VTable;

    public HResult GetGCInterestingInfoData(ulong interestingInfoAddr, out DacpGCInterestingInfoData data)
    {
        fixed (DacpGCInterestingInfoData* p = &data)
            return VT.GetGCInterestingInfoData(Self, interestingInfoAddr, p);
    }

    public HResult GetGCInterestingInfoStaticData(out DacpGCInterestingInfoData data)
    {
        fixed (DacpGCInterestingInfoData* p = &data)
            return VT.GetGCInterestingInfoStaticData(Self, p);
    }

    public HResult GetGCGlobalMechanisms(Span<nuint> globalMechanisms)
    {
        if (globalMechanisms.Length < MaxGlobalGcMechanismsCount)
            return new HResult(unchecked((int)0x80070057)); // E_INVALIDARG

        fixed (nuint* p = globalMechanisms)
            return VT.GetGCGlobalMechanisms(Self, p);
    }

    /// <summary>DAC_MAX_GLOBAL_GC_MECHANISMS_COUNT from dacprivate.h</summary>
    public const int MaxGlobalGcMechanismsCount = 6;
}

[StructLayout(LayoutKind.Sequential)]
internal readonly unsafe struct ISOSDacInterface3VTable
{
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, DacpGCInterestingInfoData*, int> GetGCInterestingInfoData;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, DacpGCInterestingInfoData*, int> GetGCInterestingInfoStaticData;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, nuint*, int> GetGCGlobalMechanisms;
}
