using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace DacInterop;

/// <summary>
/// Standard COM HRESULT values and convenience wrapper.
/// </summary>
public struct HResult
{
    public const int S_OK = 0;
    public const int S_FALSE = 1;
    public const int E_FAIL = unchecked((int)0x80004005);
    public const int E_INVALIDARG = unchecked((int)0x80070057);
    public const int E_NOTIMPL = unchecked((int)0x80004001);
    public const int E_NOINTERFACE = unchecked((int)0x80004002);
    public const int E_OUTOFMEMORY = unchecked((int)0x8007000E);
    public const int E_POINTER = unchecked((int)0x80004003);

    public int Value;

    public HResult(int hr) => Value = hr;

    /// <summary>True if Value == S_OK.</summary>
    public readonly bool IsOK => Value == S_OK;

    /// <summary>True if Value >= 0 (COM SUCCEEDED macro).</summary>
    public readonly bool Succeeded => Value >= 0;

    public static implicit operator HResult(int hr) => new(hr);
    public static implicit operator int(HResult hr) => hr.Value;

    /// <summary>Makes "if (hr)" equivalent to SUCCEEDED(hr).</summary>
    public static implicit operator bool(HResult hr) => hr.Value >= 0;

    public override readonly string ToString() => Value switch
    {
        S_OK => "S_OK",
        S_FALSE => "S_FALSE",
        E_FAIL => "E_FAIL",
        E_INVALIDARG => "E_INVALIDARG",
        E_NOTIMPL => "E_NOTIMPL",
        E_NOINTERFACE => "E_NOINTERFACE",
        E_OUTOFMEMORY => "E_OUTOFMEMORY",
        E_POINTER => "E_POINTER",
        _ => $"0x{Value:X8}",
    };
}

/// <summary>
/// IUnknown vtable layout — the first 3 slots of every COM interface.
/// </summary>
public unsafe struct IUnknownVTable
{
    public delegate* unmanaged[Stdcall]<IntPtr, in Guid, out IntPtr, int> QueryInterface;
    public delegate* unmanaged[Stdcall]<IntPtr, int> AddRef;
    public delegate* unmanaged[Stdcall]<IntPtr, int> Release;
}

/// <summary>
/// Static helpers for working with raw COM pointers and building vtables.
/// </summary>
public static unsafe class ComHelpers
{
    public static readonly Guid IID_IUnknown = new("00000000-0000-0000-C000-000000000046");

    /// <summary>
    /// Gets the function pointer at the given vtable slot index for a COM object.
    /// Slot 0 = QueryInterface, 1 = AddRef, 2 = Release, 3+ = interface methods.
    /// </summary>
    public static IntPtr GetVTableSlot(IntPtr comPointer, int slotIndex)
    {
        IntPtr* vtable = *(IntPtr**)comPointer;
        return vtable[slotIndex];
    }

    /// <summary>
    /// Calls QueryInterface on a raw COM pointer. Caller owns the result (already AddRef'd).
    /// Returns IntPtr.Zero on failure.
    /// </summary>
    public static IntPtr QueryInterface(IntPtr pUnknown, in Guid iid)
    {
        if (pUnknown == IntPtr.Zero)
            return IntPtr.Zero;

        IUnknownVTable* tbl = *(IUnknownVTable**)pUnknown;
        int hr = tbl->QueryInterface(pUnknown, iid, out IntPtr result);
        return hr == HResult.S_OK ? result : IntPtr.Zero;
    }

    /// <summary>Calls AddRef on a raw COM pointer.</summary>
    public static int AddRef(IntPtr pUnknown)
    {
        if (pUnknown == IntPtr.Zero)
            return 0;

        IUnknownVTable* tbl = *(IUnknownVTable**)pUnknown;
        return tbl->AddRef(pUnknown);
    }

    /// <summary>Calls Release on a raw COM pointer.</summary>
    public static int Release(IntPtr pUnknown)
    {
        if (pUnknown == IntPtr.Zero)
            return 0;

        IUnknownVTable* tbl = *(IUnknownVTable**)pUnknown;
        return tbl->Release(pUnknown);
    }

    /// <summary>
    /// Allocates a vtable with QI/AddRef/Release in the first 3 slots, followed by
    /// the specified interface method pointers. Memory is associated with the given
    /// type for lifetime management (freed when the type is unloaded).
    /// </summary>
    /// <param name="anchorType">Type to associate the memory with (for lifetime).</param>
    /// <param name="qi">QueryInterface function pointer.</param>
    /// <param name="addRef">AddRef function pointer.</param>
    /// <param name="release">Release function pointer.</param>
    /// <param name="methods">Interface-specific method function pointers (slots 3+).</param>
    /// <returns>Pointer to the allocated vtable.</returns>
    public static IntPtr AllocateVTable(Type anchorType, IntPtr qi, IntPtr addRef, IntPtr release, ReadOnlySpan<IntPtr> methods)
    {
        int totalSlots = 3 + methods.Length;
        IntPtr* vtable = (IntPtr*)RuntimeHelpers.AllocateTypeAssociatedMemory(anchorType, IntPtr.Size * totalSlots);

        vtable[0] = qi;
        vtable[1] = addRef;
        vtable[2] = release;

        for (int i = 0; i < methods.Length; i++)
            vtable[3 + i] = methods[i];

        return (IntPtr)vtable;
    }
}

/// <summary>
/// Wraps a native COM interface pointer for calling methods on DAC interfaces.
/// Handles reference counting and QueryInterface. Derived classes define a VTable
/// struct with function pointers for each interface method.
/// </summary>
public unsafe class NativeComObject : IDisposable
{
    private IntPtr _self;
    private bool _disposed;

    /// <summary>The raw COM interface pointer.</summary>
    public IntPtr Self
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _self;
        }
    }

    /// <summary>
    /// Returns a pointer past the IUnknown vtable entries, pointing at the first
    /// interface-specific method slot. Derived classes cast this to their VTable struct pointer.
    /// </summary>
    protected void* VTable
    {
        get
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            IUnknownVTable* iunk = *(IUnknownVTable**)_self;
            return iunk + 1;
        }
    }

    /// <summary>
    /// Wraps an existing COM pointer. Takes ownership — does NOT call AddRef.
    /// The pointer must already have been AddRef'd by the caller.
    /// </summary>
    public NativeComObject(IntPtr pUnknown)
    {
        if (pUnknown == IntPtr.Zero)
            throw new ArgumentNullException(nameof(pUnknown));

        _self = pUnknown;
    }

    /// <summary>
    /// Wraps a COM pointer by QueryInterface'ing for the desired interface.
    /// Releases the original pointer; holds the QI'd pointer.
    /// </summary>
    public NativeComObject(IntPtr pUnknown, in Guid iid)
    {
        if (pUnknown == IntPtr.Zero)
            throw new ArgumentNullException(nameof(pUnknown));

        IUnknownVTable* tbl = *(IUnknownVTable**)pUnknown;
        int hr = tbl->QueryInterface(pUnknown, iid, out IntPtr result);
        tbl->Release(pUnknown);

        if (hr != HResult.S_OK)
            throw new InvalidCastException($"QueryInterface({iid}) failed: hr=0x{hr:X8}");

        _self = result;
    }

    /// <summary>Calls QueryInterface for the specified IID. Returns IntPtr.Zero if unsupported.</summary>
    public IntPtr QueryInterface(in Guid iid)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        IUnknownVTable* tbl = *(IUnknownVTable**)_self;
        int hr = tbl->QueryInterface(_self, iid, out IntPtr result);
        return hr == HResult.S_OK ? result : IntPtr.Zero;
    }

    /// <summary>Increments the reference count.</summary>
    public int AddRef()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        IUnknownVTable* tbl = *(IUnknownVTable**)_self;
        return tbl->AddRef(_self);
    }

    /// <summary>Decrements the reference count.</summary>
    public int Release()
    {
        if (_self == IntPtr.Zero)
            return 0;

        IUnknownVTable* tbl = *(IUnknownVTable**)_self;
        return tbl->Release(_self);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (!_disposed)
        {
            Release();
            _self = IntPtr.Zero;
            _disposed = true;
        }
    }

    ~NativeComObject() => Dispose(false);

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }
}
