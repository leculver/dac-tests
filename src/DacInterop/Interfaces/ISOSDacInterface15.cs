using System.Runtime.InteropServices;

namespace DacInterop;

/// <summary>
/// Managed wrapper for the native ISOSDacInterface15 COM interface.
///
/// UUID: 7ed81261-52a9-4a23-a358-c3313dea30a8
/// Defined in: runtime/src/coreclr/inc/sospriv.idl
/// </summary>
public sealed unsafe class SosDac15 : NativeComObject
{
    public static readonly Guid IID = new("7ed81261-52a9-4a23-a358-c3313dea30a8");

    public SosDac15(IntPtr pUnknown) : base(pUnknown) { }

    private ref readonly ISOSDacInterface15VTable VT
        => ref *(ISOSDacInterface15VTable*)VTable;

    /// <summary>
    /// Returns a COM enumerator for all method slots in the given MethodTable.
    /// Caller owns the returned ISOSMethodEnum pointer.
    /// </summary>
    public HResult GetMethodTableSlotEnumerator(ulong mt, out IntPtr enumerator)
    {
        fixed (IntPtr* p = &enumerator)
            return VT.GetMethodTableSlotEnumerator(Self, mt, p);
    }
}

[StructLayout(LayoutKind.Sequential)]
internal readonly unsafe struct ISOSDacInterface15VTable
{
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong, IntPtr*, int> GetMethodTableSlotEnumerator;
}
