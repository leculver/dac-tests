using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using DacInterop;
using Xunit;

namespace DacTests;

public class HResultTests
{
    [Fact]
    public void IsOK_ReturnsTrueOnlyForSOK()
    {
        Assert.True(new HResult(HResult.S_OK).IsOK);
        Assert.False(new HResult(HResult.S_FALSE).IsOK);
        Assert.False(new HResult(HResult.E_FAIL).IsOK);
    }

    [Fact]
    public void Succeeded_ReturnsTrueForNonNegative()
    {
        Assert.True(new HResult(HResult.S_OK).Succeeded);
        Assert.True(new HResult(HResult.S_FALSE).Succeeded);
        Assert.False(new HResult(HResult.E_FAIL).Succeeded);
        Assert.False(new HResult(HResult.E_INVALIDARG).Succeeded);
        Assert.False(new HResult(HResult.E_NOINTERFACE).Succeeded);
    }

    [Fact]
    public void ImplicitBool_MatchesSucceeded()
    {
        HResult ok = HResult.S_OK;
        HResult sFalse = HResult.S_FALSE;
        HResult fail = HResult.E_FAIL;

        Assert.True(ok);
        Assert.True(sFalse);
        Assert.False(fail);
    }

    [Fact]
    public void ImplicitInt_RoundTrips()
    {
        HResult hr = HResult.E_NOTIMPL;
        int val = hr;
        Assert.Equal(HResult.E_NOTIMPL, val);
    }

    [Fact]
    public void ToString_ReturnsKnownNames()
    {
        Assert.Equal("S_OK", new HResult(HResult.S_OK).ToString());
        Assert.Equal("S_FALSE", new HResult(HResult.S_FALSE).ToString());
        Assert.Equal("E_FAIL", new HResult(HResult.E_FAIL).ToString());
        Assert.Equal("E_INVALIDARG", new HResult(HResult.E_INVALIDARG).ToString());
        Assert.Equal("E_NOTIMPL", new HResult(HResult.E_NOTIMPL).ToString());
        Assert.Equal("E_NOINTERFACE", new HResult(HResult.E_NOINTERFACE).ToString());
        Assert.Equal("E_OUTOFMEMORY", new HResult(HResult.E_OUTOFMEMORY).ToString());
        Assert.Equal("E_POINTER", new HResult(HResult.E_POINTER).ToString());
    }

    [Fact]
    public void ToString_FormatsUnknownAsHex()
    {
        HResult hr = new(0x12345678);
        Assert.Equal("0x12345678", hr.ToString());
    }
}

/// <summary>
/// Tests for ComHelpers, NativeComObject using a fake COM object allocated in managed memory.
/// </summary>
public unsafe class ComHelpersTests : IDisposable
{
    private static readonly Guid FakeIID = new("AAAAAAAA-BBBB-CCCC-DDDD-EEEEEEEEEEEE");
    private static readonly Guid UnknownIID = new("11111111-2222-3333-4444-555555555555");

    // Ref count for the fake COM object
    private static int s_refCount;

    // The COM "object" — a pointer to a pointer to a vtable
    private IntPtr _fakeComObject;

    public ComHelpersTests()
    {
        s_refCount = 1;
        _fakeComObject = AllocateFakeComObject();
    }

    public void Dispose()
    {
        if (_fakeComObject != IntPtr.Zero)
        {
            IntPtr* vtablePtr = *(IntPtr**)_fakeComObject;
            Marshal.FreeHGlobal((IntPtr)vtablePtr);
            Marshal.FreeHGlobal(_fakeComObject);
            _fakeComObject = IntPtr.Zero;
        }
    }

    [Fact]
    public void GetVTableSlot_ReadsCorrectSlots()
    {
        IntPtr slot0 = ComHelpers.GetVTableSlot(_fakeComObject, 0); // QI
        IntPtr slot1 = ComHelpers.GetVTableSlot(_fakeComObject, 1); // AddRef
        IntPtr slot2 = ComHelpers.GetVTableSlot(_fakeComObject, 2); // Release
        IntPtr slot3 = ComHelpers.GetVTableSlot(_fakeComObject, 3); // FakeMethod

        Assert.NotEqual(IntPtr.Zero, slot0);
        Assert.NotEqual(IntPtr.Zero, slot1);
        Assert.NotEqual(IntPtr.Zero, slot2);
        Assert.NotEqual(IntPtr.Zero, slot3);

        // All slots should be different (different function pointers)
        Assert.NotEqual(slot0, slot1);
        Assert.NotEqual(slot1, slot2);
    }

    [Fact]
    public void AddRef_IncrementsRefCount()
    {
        int before = s_refCount;
        int result = ComHelpers.AddRef(_fakeComObject);
        Assert.Equal(before + 1, result);
        Assert.Equal(before + 1, s_refCount);
    }

    [Fact]
    public void Release_DecrementsRefCount()
    {
        s_refCount = 5;
        int result = ComHelpers.Release(_fakeComObject);
        Assert.Equal(4, result);
        Assert.Equal(4, s_refCount);
    }

    [Fact]
    public void QueryInterface_ReturnsPointerForKnownIID()
    {
        IntPtr result = ComHelpers.QueryInterface(_fakeComObject, FakeIID);
        Assert.NotEqual(IntPtr.Zero, result);
        // QI does AddRef, so undo it
        ComHelpers.Release(_fakeComObject);
    }

    [Fact]
    public void QueryInterface_ReturnsZeroForUnknownIID()
    {
        IntPtr result = ComHelpers.QueryInterface(_fakeComObject, UnknownIID);
        Assert.Equal(IntPtr.Zero, result);
    }

    [Fact]
    public void QueryInterface_ReturnsZeroForNullPointer()
    {
        IntPtr result = ComHelpers.QueryInterface(IntPtr.Zero, FakeIID);
        Assert.Equal(IntPtr.Zero, result);
    }

    [Fact]
    public void AddRef_ReturnsZeroForNullPointer()
    {
        Assert.Equal(0, ComHelpers.AddRef(IntPtr.Zero));
    }

    [Fact]
    public void Release_ReturnsZeroForNullPointer()
    {
        Assert.Equal(0, ComHelpers.Release(IntPtr.Zero));
    }

    [Fact]
    public void AllocateVTable_CreatesCorrectLayout()
    {
        IntPtr qi = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)&FakeQueryInterface;
        IntPtr addRef = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, int>)&FakeAddRef;
        IntPtr release = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, int>)&FakeRelease;
        IntPtr method1 = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, int>)&FakeAddRef; // reuse as placeholder

        ReadOnlySpan<IntPtr> methods = [method1];
        IntPtr vtable = ComHelpers.AllocateVTable(typeof(ComHelpersTests), qi, addRef, release, methods);

        IntPtr* slots = (IntPtr*)vtable;
        Assert.Equal(qi, slots[0]);
        Assert.Equal(addRef, slots[1]);
        Assert.Equal(release, slots[2]);
        Assert.Equal(method1, slots[3]);
    }

    // --- NativeComObject tests ---

    [Fact]
    public void NativeComObject_WrapsPointer()
    {
        // AddRef so NativeComObject can Release on dispose
        ComHelpers.AddRef(_fakeComObject);
        using var obj = new NativeComObject(_fakeComObject);
        Assert.Equal(_fakeComObject, obj.Self);
    }

    [Fact]
    public void NativeComObject_ThrowsOnNull()
    {
        Assert.Throws<ArgumentNullException>(() => new NativeComObject(IntPtr.Zero));
    }

    [Fact]
    public void NativeComObject_QI_ReturnsPointerForKnownIID()
    {
        ComHelpers.AddRef(_fakeComObject);
        using var obj = new NativeComObject(_fakeComObject);

        IntPtr result = obj.QueryInterface(FakeIID);
        Assert.NotEqual(IntPtr.Zero, result);
        ComHelpers.Release(result);
    }

    [Fact]
    public void NativeComObject_QI_ReturnsZeroForUnknownIID()
    {
        ComHelpers.AddRef(_fakeComObject);
        using var obj = new NativeComObject(_fakeComObject);

        IntPtr result = obj.QueryInterface(UnknownIID);
        Assert.Equal(IntPtr.Zero, result);
    }

    [Fact]
    public void NativeComObject_QIConstructor_SucceedsForKnownIID()
    {
        // QI constructor releases the input and holds the QI'd result.
        // AddRef twice: once for the QI constructor to release, once for the QI result.
        ComHelpers.AddRef(_fakeComObject);
        ComHelpers.AddRef(_fakeComObject);
        using var obj = new NativeComObject(_fakeComObject, FakeIID);
        Assert.NotEqual(IntPtr.Zero, obj.Self);
    }

    [Fact]
    public void NativeComObject_QIConstructor_ThrowsForUnknownIID()
    {
        ComHelpers.AddRef(_fakeComObject);
        Assert.Throws<InvalidCastException>(() => new NativeComObject(_fakeComObject, UnknownIID));
    }

    [Fact]
    public void NativeComObject_Dispose_Releases()
    {
        ComHelpers.AddRef(_fakeComObject);
        int before = s_refCount;

        var obj = new NativeComObject(_fakeComObject);
        obj.Dispose();

        Assert.Equal(before - 1, s_refCount);
    }

    [Fact]
    public void NativeComObject_Self_ThrowsAfterDispose()
    {
        ComHelpers.AddRef(_fakeComObject);
        var obj = new NativeComObject(_fakeComObject);
        obj.Dispose();

        Assert.Throws<ObjectDisposedException>(() => _ = obj.Self);
    }

    // --- Fake COM vtable implementation ---

    private IntPtr AllocateFakeComObject()
    {
        // Allocate vtable: QI, AddRef, Release, + 1 fake method = 4 slots
        IntPtr* vtable = (IntPtr*)Marshal.AllocHGlobal(IntPtr.Size * 4);
        vtable[0] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, Guid*, IntPtr*, int>)&FakeQueryInterface;
        vtable[1] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, int>)&FakeAddRef;
        vtable[2] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, int>)&FakeRelease;
        vtable[3] = (IntPtr)(delegate* unmanaged[Stdcall]<IntPtr, int>)&FakeMethod;

        // Allocate COM object: pointer to vtable
        IntPtr obj = Marshal.AllocHGlobal(IntPtr.Size);
        *(IntPtr*)obj = (IntPtr)vtable;

        return obj;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int FakeQueryInterface(IntPtr self, Guid* iid, IntPtr* ppv)
    {
        if (*iid == FakeIID || *iid == ComHelpers.IID_IUnknown)
        {
            s_refCount++;
            *ppv = self;
            return HResult.S_OK;
        }

        *ppv = IntPtr.Zero;
        return HResult.E_NOINTERFACE;
    }

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int FakeAddRef(IntPtr self) => ++s_refCount;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int FakeRelease(IntPtr self) => --s_refCount;

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvStdcall)])]
    private static int FakeMethod(IntPtr self) => HResult.S_OK;
}
