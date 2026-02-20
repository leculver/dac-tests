using System.Runtime.InteropServices;

namespace DacInterop;

/// <summary>
/// Managed wrapper for the native ISOSDacInterface5 COM interface.
///
/// UUID: 127d6abe-6c86-4e48-8e7b-220781c58101
/// Defined in: runtime/src/coreclr/inc/sospriv.idl
/// </summary>
public sealed unsafe class SosDac5 : NativeComObject
{
    public static readonly Guid IID = new("127d6abe-6c86-4e48-8e7b-220781c58101");

    public SosDac5(IntPtr pUnknown) : base(pUnknown) { }

    private ref readonly ISOSDacInterface5VTable VT
        => ref *(ISOSDacInterface5VTable*)VTable;

    public HResult GetTieredVersions(ulong methodDesc, int rejitId, Span<DacpTieredVersionData> nativeCodeAddrs, out int needed)
    {
        fixed (DacpTieredVersionData* p = nativeCodeAddrs)
        fixed (int* pNeeded = &needed)
            return VT.GetTieredVersions(Self, methodDesc, rejitId, p, nativeCodeAddrs.Length, pNeeded);
    }
}

[StructLayout(LayoutKind.Sequential)]
internal readonly unsafe struct ISOSDacInterface5VTable
{
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, int, DacpTieredVersionData*, int, int*, int> GetTieredVersions;
}
