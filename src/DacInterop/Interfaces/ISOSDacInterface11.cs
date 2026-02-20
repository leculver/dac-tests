using System.Runtime.InteropServices;

namespace DacInterop;

/// <summary>
/// Managed wrapper for the native ISOSDacInterface11 COM interface.
///
/// UUID: 96BA1DB9-14CD-4492-8065-1CAAECF6E5CF
/// Defined in: runtime/src/coreclr/inc/sospriv.idl
/// </summary>
public sealed unsafe class SosDac11 : NativeComObject
{
    public static readonly Guid IID = new("96BA1DB9-14CD-4492-8065-1CAAECF6E5CF");

    public SosDac11(IntPtr pUnknown) : base(pUnknown) { }

    private ref readonly ISOSDacInterface11VTable VT
        => ref *(ISOSDacInterface11VTable*)VTable;

    public HResult IsTrackedType(ulong objAddr, out int isTrackedType, out int hasTaggedMemory)
    {
        fixed (int* pTracked = &isTrackedType)
        fixed (int* pTagged = &hasTaggedMemory)
            return VT.IsTrackedType(Self, objAddr, pTracked, pTagged);
    }

    public HResult GetTaggedMemory(ulong objAddr, out ulong taggedMemory, out nuint taggedMemorySizeInBytes)
    {
        fixed (ulong* pMem = &taggedMemory)
        fixed (nuint* pSize = &taggedMemorySizeInBytes)
            return VT.GetTaggedMemory(Self, objAddr, pMem, pSize);
    }
}

[StructLayout(LayoutKind.Sequential)]
internal readonly unsafe struct ISOSDacInterface11VTable
{
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, int*, int*, int> IsTrackedType;
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, ulong*, nuint*, int> GetTaggedMemory;
}
