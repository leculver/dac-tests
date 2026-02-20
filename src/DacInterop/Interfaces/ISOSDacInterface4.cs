using System.Runtime.InteropServices;

namespace DacInterop;

/// <summary>
/// Managed wrapper for the native ISOSDacInterface4 COM interface.
///
/// UUID: 74B9D34C-A612-4B07-93DD-5462178FCE11
/// Defined in: runtime/src/coreclr/inc/sospriv.idl
/// </summary>
public sealed unsafe class SosDac4 : NativeComObject
{
    public static readonly Guid IID = new("74B9D34C-A612-4B07-93DD-5462178FCE11");

    public SosDac4(IntPtr pUnknown) : base(pUnknown) { }

    private ref readonly ISOSDacInterface4VTable VT
        => ref *(ISOSDacInterface4VTable*)VTable;

    public HResult GetClrNotification(Span<ulong> arguments, out int needed)
    {
        fixed (ulong* pArgs = arguments)
        fixed (int* pNeeded = &needed)
            return VT.GetClrNotification(Self, pArgs, arguments.Length, pNeeded);
    }
}

[StructLayout(LayoutKind.Sequential)]
internal readonly unsafe struct ISOSDacInterface4VTable
{
    public readonly delegate* unmanaged[Stdcall]<IntPtr, ulong*, int, int*, int> GetClrNotification;
}
