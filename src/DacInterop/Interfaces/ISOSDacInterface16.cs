using System.Runtime.InteropServices;

namespace DacInterop;

/// <summary>
/// Managed wrapper for the native ISOSDacInterface16 COM interface.
///
/// UUID: 4ba12ff8-daac-4e43-ac56-98cf8d5c595d
/// Defined in: runtime/src/coreclr/inc/sospriv.idl
/// </summary>
public sealed unsafe class SosDac16 : NativeComObject
{
    public static readonly Guid IID = new("4ba12ff8-daac-4e43-ac56-98cf8d5c595d");

    public SosDac16(IntPtr pUnknown) : base(pUnknown) { }

    private ref readonly ISOSDacInterface16VTable VT
        => ref *(ISOSDacInterface16VTable*)VTable;

    public HResult GetGCDynamicAdaptationMode(out int dynamicAdaptationMode)
    {
        fixed (int* p = &dynamicAdaptationMode)
            return VT.GetGCDynamicAdaptationMode(Self, p);
    }
}

[StructLayout(LayoutKind.Sequential)]
internal readonly unsafe struct ISOSDacInterface16VTable
{
    public readonly delegate* unmanaged[Stdcall]<IntPtr, int*, int> GetGCDynamicAdaptationMode;
}
