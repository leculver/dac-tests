using DacInterop;
using Xunit;
using Xunit.Abstractions;

namespace DacTests;

/// <summary>
/// Systematic tests for ISOSDacInterface2:
///   GetObjectExceptionData, IsRCWDCOMProxy
///
/// Each method is tested with:
///   1. Valid inputs (obtained by walking real data from the dump)
///   2. Zero/null address (should return E_INVALIDARG or E_FAIL, not crash)
///   3. Garbage address (should return error, not crash)
/// </summary>
public class ISOSDacInterface2Tests : DacTestBase
{
    private const ulong GarbageAddr = 0xDEAD_BEEF_CAFE_BABEul;

    public ISOSDacInterface2Tests(DacTestFixture fixture, ITestOutputHelper output)
        : base(fixture, output) { }

    // ====================================================================
    // Helpers
    // ====================================================================

    /// <summary>
    /// Attempts to QI for ISOSDacInterface2. Returns null if not supported.
    /// </summary>
    private SosDac2? GetSosDac2()
    {
        IntPtr ptr = Fixture.Dac.QueryInterface(SosDac2.IID);
        return ptr != IntPtr.Zero ? new SosDac2(ptr) : null;
    }

    /// <summary>
    /// Reads a pointer (ulong) from virtual memory in the dump.
    /// </summary>
    private bool ReadPointer(ulong address, out ulong value)
    {
        value = 0;
        Span<byte> buf = stackalloc byte[8];
        int read = Fixture.Memory.ReadMemory(address, buf);
        if (read < 8) return false;
        value = System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(buf);
        return true;
    }

    /// <summary>
    /// Finds a valid managed exception object by walking threads' LastThrownObjectHandle.
    /// The CrashApp crashes via an unhandled exception, so at least one thread should
    /// have a thrown exception.
    /// </summary>
    private ulong GetFirstExceptionObject()
    {
        HResult hr = Fixture.SosDac.GetThreadStoreData(out var store);
        if (!hr.Succeeded) return 0;

        ulong current = store.FirstThread;
        int count = 0;
        while (current != 0 && count < store.ThreadCount + 5)
        {
            hr = Fixture.SosDac.GetThreadData(current, out var threadData);
            if (hr.Succeeded && threadData.LastThrownObjectHandle != 0)
            {
                if (ReadPointer(threadData.LastThrownObjectHandle, out ulong objAddr) && objAddr != 0)
                {
                    hr = Fixture.SosDac.GetObjectData(objAddr, out var objData);
                    if (hr.Succeeded && objData.MethodTable != 0)
                        return objAddr;
                }
            }

            current = threadData.NextThread;
            count++;
        }

        return 0;
    }

    /// <summary>
    /// Finds any valid managed object from thread data.
    /// </summary>
    private ulong GetFirstObject()
    {
        // Exception objects are also valid managed objects
        return GetFirstExceptionObject();
    }

    // ====================================================================
    // GetObjectExceptionData
    // ====================================================================

    [Fact]
    public void GetObjectExceptionData_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;
        using var dac2 = GetSosDac2();
        if (dac2 is null) { Output?.WriteLine("ISOSDacInterface2 not supported — skipping"); return; }

        HResult hr = dac2.GetObjectExceptionData(0, out _);
        Assert.False(hr.Succeeded, "GetObjectExceptionData(0) should fail");
        Output?.WriteLine($"GetObjectExceptionData(0): hr={hr}");
    }

    [Fact]
    public void GetObjectExceptionData_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;
        using var dac2 = GetSosDac2();
        if (dac2 is null) { Output?.WriteLine("ISOSDacInterface2 not supported — skipping"); return; }

        HResult hr = dac2.GetObjectExceptionData(GarbageAddr, out _);
        Assert.False(hr.Succeeded, "GetObjectExceptionData(garbage) should fail");
        Output?.WriteLine($"GetObjectExceptionData(garbage): hr={hr}");
    }

    [Fact]
    public void GetObjectExceptionData_ValidExceptionObject()
    {
        if (SkipIfUnavailable()) return;
        using var dac2 = GetSosDac2();
        if (dac2 is null) { Output?.WriteLine("ISOSDacInterface2 not supported — skipping"); return; }

        ulong excObj = GetFirstExceptionObject();
        if (excObj == 0) { Output?.WriteLine("No exception object found — skipping"); return; }

        HResult hr = dac2.GetObjectExceptionData(excObj, out var data);
        // The call may succeed or fail if the object isn't actually an Exception,
        // but it must not crash.
        Output?.WriteLine($"GetObjectExceptionData(0x{excObj:X}): hr={hr}");
        if (hr.Succeeded)
        {
            Output?.WriteLine($"  Message=0x{data.Message:X}");
            Output?.WriteLine($"  InnerException=0x{data.InnerException:X}");
            Output?.WriteLine($"  StackTrace=0x{data.StackTrace:X}");
            Output?.WriteLine($"  HResult=0x{data.HResult:X}");
            Output?.WriteLine($"  XCode=0x{data.XCode:X}");
        }
    }

    [Fact]
    public void GetObjectExceptionData_NonExceptionObject()
    {
        if (SkipIfUnavailable()) return;
        using var dac2 = GetSosDac2();
        if (dac2 is null) { Output?.WriteLine("ISOSDacInterface2 not supported — skipping"); return; }

        // Try using System.Object's MethodTable address as an "object" — it's not a valid
        // object, but it exercises the validation path
        HResult hr = Fixture.SosDac.GetUsefulGlobals(out var globals);
        if (!hr.Succeeded || globals.ObjectMethodTable == 0)
        {
            Output?.WriteLine("Cannot get useful globals — skipping");
            return;
        }

        // Pass the MethodTable as if it were an object address — definitely not an exception
        hr = dac2.GetObjectExceptionData(globals.ObjectMethodTable, out _);
        Output?.WriteLine($"GetObjectExceptionData(ObjectMT=0x{globals.ObjectMethodTable:X}): hr={hr}");
        // Should return error or succeed with garbage, but must not crash
    }

    // ====================================================================
    // IsRCWDCOMProxy
    // ====================================================================

    [Fact]
    public void IsRCWDCOMProxy_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;
        using var dac2 = GetSosDac2();
        if (dac2 is null) { Output?.WriteLine("ISOSDacInterface2 not supported — skipping"); return; }

        HResult hr = dac2.IsRCWDCOMProxy(0, out int isDCOM);
        Output?.WriteLine($"IsRCWDCOMProxy(0): hr={hr}, isDCOMProxy={isDCOM}");
        // Should return error, not crash
    }

    [Fact]
    public void IsRCWDCOMProxy_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;
        using var dac2 = GetSosDac2();
        if (dac2 is null) { Output?.WriteLine("ISOSDacInterface2 not supported — skipping"); return; }

        HResult hr = dac2.IsRCWDCOMProxy(GarbageAddr, out int isDCOM);
        Output?.WriteLine($"IsRCWDCOMProxy(garbage): hr={hr}, isDCOMProxy={isDCOM}");
        // Should return error, not crash
    }

    [Fact]
    public void IsRCWDCOMProxy_ValidObjectAddr()
    {
        if (SkipIfUnavailable()) return;
        using var dac2 = GetSosDac2();
        if (dac2 is null) { Output?.WriteLine("ISOSDacInterface2 not supported — skipping"); return; }

        ulong obj = GetFirstObject();
        if (obj == 0) { Output?.WriteLine("No managed object found — skipping"); return; }

        // A regular .NET object is not an RCW, so this should return S_OK with isDCOMProxy=0,
        // or E_INVALIDARG. Either way it must not crash.
        HResult hr = dac2.IsRCWDCOMProxy(obj, out int isDCOM);
        Output?.WriteLine($"IsRCWDCOMProxy(0x{obj:X}): hr={hr}, isDCOMProxy={isDCOM}");
    }

    // ====================================================================
    // Interface availability
    // ====================================================================

    [Fact]
    public void ISOSDacInterface2_CanBeQueried()
    {
        if (SkipIfUnavailable()) return;
        using var dac2 = GetSosDac2();
        // Just verify QI succeeds or fails gracefully
        Output?.WriteLine(dac2 is not null
            ? "ISOSDacInterface2 is available"
            : "ISOSDacInterface2 is NOT available (QI returned E_NOINTERFACE)");
    }
}
