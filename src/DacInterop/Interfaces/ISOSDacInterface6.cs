using System.Runtime.InteropServices;

namespace DacInterop;

/// <summary>
/// Managed wrapper for the native ISOSDacInterface6 COM interface.
///
/// UUID: 11206399-4B66-4EDB-98EA-85654E59AD45
/// Defined in: runtime/src/coreclr/inc/sospriv.idl
/// </summary>
public sealed unsafe class SosDac6 : NativeComObject
{
    public static readonly Guid IID = new("11206399-4B66-4EDB-98EA-85654E59AD45");

    public SosDac6(IntPtr pUnknown) : base(pUnknown) { }

    private ref readonly ISOSDacInterface6VTable VT
        => ref *(ISOSDacInterface6VTable*)VTable;

    public HResult GetMethodTableCollectibleData(ulong mt, out DacpMethodTableCollectibleData data)
    {
        fixed (DacpMethodTableCollectibleData* p = &data)
            return VT.GetMethodTableCollectibleData(Self, mt, p);
    }
}

[StructLayout(LayoutKind.Sequential)]
internal readonly unsafe struct ISOSDacInterface6VTable
{
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, DacpMethodTableCollectibleData*, int> GetMethodTableCollectibleData;
}
