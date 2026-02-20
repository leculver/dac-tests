using System.Runtime.InteropServices;
using DacInterop;
using Xunit;
using Xunit.Abstractions;

namespace DacTests;

/// <summary>
/// Systematic tests for ISOSDacInterface — Group 3:
///   GetObjectData, GetObjectStringData, GetObjectClassName,
///   GetMethodTableName, GetMethodTableData, GetMethodTableSlot,
///   GetMethodTableFieldData, GetMethodTableTransparencyData,
///   GetMethodTableForEEClass, GetFieldDescData,
///   GetFrameName, GetPEFileBase, GetPEFileName
///
/// Each method is tested with:
///   1. Valid inputs (obtained by walking real data from the dump)
///   2. Zero/null address (should return E_INVALIDARG or E_FAIL, not crash)
///   3. Garbage address (should return error, not crash)
/// </summary>
public class ISOSDacInterfaceTests_Group3 : DacTestBase
{
    private const ulong GarbageAddr = 0xDEAD_BEEF_CAFE_BABEul;

    public ISOSDacInterfaceTests_Group3(DacTestFixture fixture, ITestOutputHelper output)
        : base(fixture, output) { }

    // ====================================================================
    // Helpers
    // ====================================================================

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

    private ulong GetFirstModule()
    {
        HResult hr = Fixture.SosDac.GetAppDomainStoreData(out var store);
        Assert.True(hr.Succeeded, $"GetAppDomainStoreData failed: {hr}");
        if (store.DomainCount == 0) return 0;

        ulong[] domains = new ulong[store.DomainCount];
        hr = Fixture.SosDac.GetAppDomainList(domains, out uint domainCount);
        Assert.True(hr.Succeeded, $"GetAppDomainList failed: {hr}");
        if (domainCount == 0) return 0;

        ulong[] assemblies = new ulong[128];
        hr = Fixture.SosDac.GetAssemblyList(domains[0], assemblies, out int asmCount);
        Assert.True(hr.Succeeded, $"GetAssemblyList failed: {hr}");
        if (asmCount == 0) return 0;

        ulong[] modules = new ulong[16];
        hr = Fixture.SosDac.GetAssemblyModuleList(assemblies[0], modules, out uint modCount);
        Assert.True(hr.Succeeded, $"GetAssemblyModuleList failed: {hr}");
        return modCount > 0 ? modules[0] : 0;
    }

    private ulong GetFirstMethodTable()
    {
        ulong module = GetFirstModule();
        if (module == 0) return 0;

        // Probe first method tokens to find a MethodDesc, then get its MethodTable
        for (uint i = 1; i <= 20; i++)
        {
            uint token = 0x06000000 | i;
            HResult hr = Fixture.SosDac.GetMethodDescFromToken(module, token, out ulong md);
            if (!hr.Succeeded || md == 0) continue;

            hr = Fixture.SosDac.GetMethodDescData(md, 0, out var data);
            if (hr.Succeeded && data.MethodTablePtr != 0)
                return data.MethodTablePtr;
        }
        return 0;
    }

    /// <summary>
    /// Gets a valid MethodTable using GetUsefulGlobals (System.Object MT).
    /// </summary>
    private ulong GetObjectMethodTable()
    {
        HResult hr = Fixture.SosDac.GetUsefulGlobals(out var globals);
        if (hr.Succeeded && globals.ObjectMethodTable != 0)
            return globals.ObjectMethodTable;
        return GetFirstMethodTable();
    }

    /// <summary>
    /// Gets the String MethodTable from useful globals.
    /// </summary>
    private ulong GetStringMethodTable()
    {
        HResult hr = Fixture.SosDac.GetUsefulGlobals(out var globals);
        return hr.Succeeded ? globals.StringMethodTable : 0;
    }

    /// <summary>
    /// Finds a valid managed object on the GC heap by walking threads and looking
    /// at the domain's first object, or by using the thread store.
    /// Falls back to walking the heap if needed.
    /// </summary>
    private ulong GetFirstObject()
    {
        // Try to find an object via thread's lastThrownObjectHandle or similar
        HResult hr = Fixture.SosDac.GetThreadStoreData(out var store);
        if (!hr.Succeeded) return 0;

        ulong current = store.FirstThread;
        int count = 0;
        while (current != 0 && count < store.ThreadCount + 5)
        {
            hr = Fixture.SosDac.GetThreadData(current, out var threadData);
            if (hr.Succeeded && threadData.LastThrownObjectHandle != 0)
            {
                // Read the object reference from the handle
                ulong objAddr = 0;
                if (ReadPointer(threadData.LastThrownObjectHandle, out objAddr) && objAddr != 0)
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
    /// Gets the EEClass from a MethodTable for testing GetMethodTableForEEClass.
    /// </summary>
    private ulong GetFirstEEClass()
    {
        ulong mt = GetFirstMethodTable();
        if (mt == 0) return 0;

        HResult hr = Fixture.SosDac.GetMethodTableData(mt, out var data);
        return hr.Succeeded ? data.Class : 0;
    }

    /// <summary>
    /// Gets the first field descriptor from a MethodTable that has fields.
    /// </summary>
    private ulong GetFirstFieldDesc()
    {
        ulong mt = GetObjectMethodTable();
        if (mt == 0) mt = GetFirstMethodTable();
        if (mt == 0) return 0;

        HResult hr = Fixture.SosDac.GetMethodTableFieldData(mt, out var fieldData);
        if (hr.Succeeded && fieldData.FirstField != 0)
            return fieldData.FirstField;

        // Try a few more method tables
        ulong module = GetFirstModule();
        if (module == 0) return 0;

        for (uint i = 1; i <= 30; i++)
        {
            uint token = 0x06000000 | i;
            hr = Fixture.SosDac.GetMethodDescFromToken(module, token, out ulong md);
            if (!hr.Succeeded || md == 0) continue;

            hr = Fixture.SosDac.GetMethodDescData(md, 0, out var mdData);
            if (!hr.Succeeded || mdData.MethodTablePtr == 0) continue;

            hr = Fixture.SosDac.GetMethodTableFieldData(mdData.MethodTablePtr, out var fd);
            if (hr.Succeeded && fd.FirstField != 0)
                return fd.FirstField;
        }

        return 0;
    }

    /// <summary>
    /// Gets a PEFile/PEAssembly address from the first module.
    /// </summary>
    private ulong GetFirstPEFile()
    {
        ulong module = GetFirstModule();
        if (module == 0) return 0;

        HResult hr = Fixture.SosDac.GetModuleData(module, out var data);
        return hr.Succeeded ? data.PEAssembly : 0;
    }

    // ====================================================================
    // GetObjectData
    // ====================================================================

    [Fact]
    public void GetObjectData_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetObjectData(0, out _);
        Assert.False(hr.Succeeded, "GetObjectData(0) should fail");
        Output?.WriteLine($"GetObjectData(0): hr={hr}");
    }

    [Fact]
    public void GetObjectData_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetObjectData(GarbageAddr, out _);
        Assert.False(hr.Succeeded, "GetObjectData(garbage) should fail");
        Output?.WriteLine($"GetObjectData(garbage): hr={hr}");
    }

    [Fact]
    public void GetObjectData_Valid()
    {
        if (SkipIfUnavailable()) return;
        ulong obj = GetFirstObject();
        if (obj == 0) { Output?.WriteLine("No managed object found; skipping."); return; }

        HResult hr = Fixture.SosDac.GetObjectData(obj, out var data);
        Assert.True(hr.Succeeded, $"GetObjectData(0x{obj:X}) failed: {hr}");
        Assert.True(data.MethodTable != 0, "MethodTable should not be null");
        Assert.True(data.Size > 0, "Object size should be > 0");
        Output?.WriteLine($"Object 0x{obj:X}: mt=0x{data.MethodTable:X}, size={data.Size}, type={data.ObjectType}");
    }

    // ====================================================================
    // GetObjectStringData
    // ====================================================================

    [Fact]
    public void GetObjectStringData_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;
        char[] buf = new char[256];
        HResult hr = Fixture.SosDac.GetObjectStringData(0, buf, out _);
        Output?.WriteLine($"GetObjectStringData(0): hr={hr}");
    }

    [Fact]
    public void GetObjectStringData_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;
        char[] buf = new char[256];
        HResult hr = Fixture.SosDac.GetObjectStringData(GarbageAddr, buf, out _);
        Output?.WriteLine($"GetObjectStringData(garbage): hr={hr}");
    }

    [Fact]
    public void GetObjectStringData_SmallBuffer()
    {
        if (SkipIfUnavailable()) return;
        ulong obj = GetFirstObject();
        if (obj == 0) { Output?.WriteLine("No managed object found; skipping."); return; }

        char[] buf = new char[1];
        HResult hr = Fixture.SosDac.GetObjectStringData(obj, buf, out uint needed);
        // May fail if obj is not a string — that's fine, should not crash
        Output?.WriteLine($"GetObjectStringData(small buf): hr={hr}, needed={needed}");
    }

    // ====================================================================
    // GetObjectClassName
    // ====================================================================

    [Fact]
    public void GetObjectClassName_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;
        char[] buf = new char[256];
        HResult hr = Fixture.SosDac.GetObjectClassName(0, buf, out _);
        Output?.WriteLine($"GetObjectClassName(0): hr={hr}");
    }

    [Fact]
    public void GetObjectClassName_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;
        char[] buf = new char[256];
        HResult hr = Fixture.SosDac.GetObjectClassName(GarbageAddr, buf, out _);
        Output?.WriteLine($"GetObjectClassName(garbage): hr={hr}");
    }

    [Fact]
    public void GetObjectClassName_Valid()
    {
        if (SkipIfUnavailable()) return;
        ulong obj = GetFirstObject();
        if (obj == 0) { Output?.WriteLine("No managed object found; skipping."); return; }

        char[] buf = new char[512];
        HResult hr = Fixture.SosDac.GetObjectClassName(obj, buf, out uint needed);
        Assert.True(hr.Succeeded, $"GetObjectClassName(0x{obj:X}) failed: {hr}");
        string name = needed > 0 ? new string(buf, 0, (int)Math.Min(needed - 1, buf.Length)) : "<empty>";
        Output?.WriteLine($"Object 0x{obj:X} class: '{name}'");
    }

    [Fact]
    public void GetObjectClassName_SmallBuffer()
    {
        if (SkipIfUnavailable()) return;
        ulong obj = GetFirstObject();
        if (obj == 0) { Output?.WriteLine("No managed object found; skipping."); return; }

        char[] buf = new char[1];
        HResult hr = Fixture.SosDac.GetObjectClassName(obj, buf, out uint needed);
        Output?.WriteLine($"GetObjectClassName(small buf): hr={hr}, needed={needed}");
    }

    // ====================================================================
    // GetMethodTableName
    // ====================================================================

    [Fact]
    public void GetMethodTableName_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;
        char[] buf = new char[256];
        HResult hr = Fixture.SosDac.GetMethodTableName(0, buf, out _);
        Output?.WriteLine($"GetMethodTableName(0): hr={hr}");
    }

    [Fact]
    public void GetMethodTableName_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;
        char[] buf = new char[256];
        HResult hr = Fixture.SosDac.GetMethodTableName(GarbageAddr, buf, out _);
        Output?.WriteLine($"GetMethodTableName(garbage): hr={hr}");
    }

    [Fact]
    public void GetMethodTableName_Valid()
    {
        if (SkipIfUnavailable()) return;
        ulong mt = GetFirstMethodTable();
        if (mt == 0) { Output?.WriteLine("No MethodTable found."); return; }

        char[] buf = new char[512];
        HResult hr = Fixture.SosDac.GetMethodTableName(mt, buf, out uint needed);
        Assert.True(hr.Succeeded, $"GetMethodTableName(0x{mt:X}) failed: {hr}");
        string name = needed > 0 ? new string(buf, 0, (int)Math.Min(needed - 1, buf.Length)) : "<empty>";
        Output?.WriteLine($"MethodTable 0x{mt:X} name: '{name}'");
    }

    [Fact]
    public void GetMethodTableName_SmallBuffer()
    {
        if (SkipIfUnavailable()) return;
        ulong mt = GetFirstMethodTable();
        if (mt == 0) { Output?.WriteLine("No MethodTable found."); return; }

        char[] buf = new char[1];
        HResult hr = Fixture.SosDac.GetMethodTableName(mt, buf, out uint needed);
        Output?.WriteLine($"GetMethodTableName(small buf): hr={hr}, needed={needed}");
    }

    [Fact]
    public void GetMethodTableName_ObjectMT()
    {
        if (SkipIfUnavailable()) return;
        ulong mt = GetObjectMethodTable();
        if (mt == 0) { Output?.WriteLine("No Object MT found."); return; }

        char[] buf = new char[512];
        HResult hr = Fixture.SosDac.GetMethodTableName(mt, buf, out uint needed);
        Assert.True(hr.Succeeded, $"GetMethodTableName(ObjectMT) failed: {hr}");
        string name = needed > 0 ? new string(buf, 0, (int)Math.Min(needed - 1, buf.Length)) : "<empty>";
        Assert.Contains("Object", name);
        Output?.WriteLine($"Object MT name: '{name}'");
    }

    // ====================================================================
    // GetMethodTableData
    // ====================================================================

    [Fact]
    public void GetMethodTableData_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetMethodTableData(0, out _);
        Assert.False(hr.Succeeded, "GetMethodTableData(0) should fail");
        Output?.WriteLine($"GetMethodTableData(0): hr={hr}");
    }

    [Fact]
    public void GetMethodTableData_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetMethodTableData(GarbageAddr, out _);
        Assert.False(hr.Succeeded, "GetMethodTableData(garbage) should fail");
        Output?.WriteLine($"GetMethodTableData(garbage): hr={hr}");
    }

    [Fact]
    public void GetMethodTableData_Valid()
    {
        if (SkipIfUnavailable()) return;
        ulong mt = GetFirstMethodTable();
        if (mt == 0) { Output?.WriteLine("No MethodTable found."); return; }

        HResult hr = Fixture.SosDac.GetMethodTableData(mt, out var data);
        Assert.True(hr.Succeeded, $"GetMethodTableData(0x{mt:X}) failed: {hr}");
        Assert.True(data.Module != 0, "Module should not be null");
        Assert.True(data.BaseSize > 0, "BaseSize should be > 0");
        Output?.WriteLine($"MT 0x{mt:X}: module=0x{data.Module:X}, class=0x{data.Class:X}, baseSize={data.BaseSize}, methods={data.NumMethods}, token=0x{data.Token:X}");
    }

    [Fact]
    public void GetMethodTableData_ObjectMT()
    {
        if (SkipIfUnavailable()) return;
        ulong mt = GetObjectMethodTable();
        if (mt == 0) { Output?.WriteLine("No Object MT found."); return; }

        HResult hr = Fixture.SosDac.GetMethodTableData(mt, out var data);
        Assert.True(hr.Succeeded, $"GetMethodTableData(ObjectMT) failed: {hr}");
        Assert.False(data.IsFree != 0, "System.Object should not be free");
        Output?.WriteLine($"Object MT: baseSize={data.BaseSize}, interfaces={data.NumInterfaces}, methods={data.NumMethods}");
    }

    // ====================================================================
    // GetMethodTableSlot
    // ====================================================================

    [Fact]
    public void GetMethodTableSlot_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetMethodTableSlot(0, 0, out _);
        Assert.False(hr.Succeeded, "GetMethodTableSlot(0) should fail");
        Output?.WriteLine($"GetMethodTableSlot(0,0): hr={hr}");
    }

    [Fact]
    public void GetMethodTableSlot_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetMethodTableSlot(GarbageAddr, 0, out _);
        Assert.False(hr.Succeeded, "GetMethodTableSlot(garbage) should fail");
        Output?.WriteLine($"GetMethodTableSlot(garbage,0): hr={hr}");
    }

    [Fact]
    public void GetMethodTableSlot_ValidSlotZero()
    {
        if (SkipIfUnavailable()) return;
        ulong mt = GetFirstMethodTable();
        if (mt == 0) { Output?.WriteLine("No MethodTable found."); return; }

        HResult hr = Fixture.SosDac.GetMethodTableData(mt, out var mtData);
        Assert.True(hr.Succeeded, $"GetMethodTableData failed: {hr}");

        if (mtData.NumVtableSlots == 0)
        {
            Output?.WriteLine("MT has no vtable slots.");
            return;
        }

        hr = Fixture.SosDac.GetMethodTableSlot(mt, 0, out ulong slotValue);
        Assert.True(hr.Succeeded, $"GetMethodTableSlot(0x{mt:X}, 0) failed: {hr}");
        Output?.WriteLine($"MT 0x{mt:X} slot[0] = 0x{slotValue:X}");
    }

    [Fact]
    public void GetMethodTableSlot_InvalidSlot()
    {
        if (SkipIfUnavailable()) return;
        ulong mt = GetFirstMethodTable();
        if (mt == 0) { Output?.WriteLine("No MethodTable found."); return; }

        // Use an extremely high slot number
        HResult hr = Fixture.SosDac.GetMethodTableSlot(mt, 0xFFFF, out ulong slotValue);
        // Should fail gracefully — should not crash
        Output?.WriteLine($"GetMethodTableSlot(valid, 0xFFFF): hr={hr}, value=0x{slotValue:X}");
    }

    [Fact]
    public void GetMethodTableSlot_WalkAllSlots()
    {
        if (SkipIfUnavailable()) return;
        ulong mt = GetObjectMethodTable();
        if (mt == 0) { Output?.WriteLine("No Object MT found."); return; }

        HResult hr = Fixture.SosDac.GetMethodTableData(mt, out var mtData);
        Assert.True(hr.Succeeded, $"GetMethodTableData failed: {hr}");

        int successCount = 0;
        for (uint slot = 0; slot < mtData.NumVtableSlots && slot < 50; slot++)
        {
            hr = Fixture.SosDac.GetMethodTableSlot(mt, slot, out ulong value);
            if (hr.Succeeded)
            {
                successCount++;
                Output?.WriteLine($"  slot[{slot}] = 0x{value:X}");
            }
        }
        Output?.WriteLine($"Walked {successCount}/{mtData.NumVtableSlots} vtable slots");
        // Some runtime builds may not resolve any slots (e.g., tiered compilation, R2R)
    }

    // ====================================================================
    // GetMethodTableFieldData
    // ====================================================================

    [Fact]
    public void GetMethodTableFieldData_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetMethodTableFieldData(0, out _);
        Assert.False(hr.Succeeded, "GetMethodTableFieldData(0) should fail");
        Output?.WriteLine($"GetMethodTableFieldData(0): hr={hr}");
    }

    [Fact]
    public void GetMethodTableFieldData_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetMethodTableFieldData(GarbageAddr, out _);
        Assert.False(hr.Succeeded, "GetMethodTableFieldData(garbage) should fail");
        Output?.WriteLine($"GetMethodTableFieldData(garbage): hr={hr}");
    }

    [Fact]
    public void GetMethodTableFieldData_Valid()
    {
        if (SkipIfUnavailable()) return;
        ulong mt = GetFirstMethodTable();
        if (mt == 0) { Output?.WriteLine("No MethodTable found."); return; }

        HResult hr = Fixture.SosDac.GetMethodTableFieldData(mt, out var data);
        // May fail for some MTs (e.g., arrays) — should not crash
        Output?.WriteLine($"GetMethodTableFieldData(0x{mt:X}): hr={hr}, instance={data.NumInstanceFields}, static={data.NumStaticFields}, firstField=0x{data.FirstField:X}");
    }

    // ====================================================================
    // GetMethodTableTransparencyData
    // ====================================================================

    [Fact]
    public void GetMethodTableTransparencyData_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetMethodTableTransparencyData(0, out _);
        Output?.WriteLine($"GetMethodTableTransparencyData(0): hr={hr}");
    }

    [Fact]
    public void GetMethodTableTransparencyData_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetMethodTableTransparencyData(GarbageAddr, out _);
        Output?.WriteLine($"GetMethodTableTransparencyData(garbage): hr={hr}");
    }

    [Fact]
    public void GetMethodTableTransparencyData_Valid()
    {
        if (SkipIfUnavailable()) return;
        ulong mt = GetFirstMethodTable();
        if (mt == 0) { Output?.WriteLine("No MethodTable found."); return; }

        HResult hr = Fixture.SosDac.GetMethodTableTransparencyData(mt, out var data);
        // May not be implemented — should not crash
        Output?.WriteLine($"GetMethodTableTransparencyData(0x{mt:X}): hr={hr}, hasCritical={data.HasCriticalTransparentInfo}");
    }

    // ====================================================================
    // GetMethodTableForEEClass
    // ====================================================================

    [Fact]
    public void GetMethodTableForEEClass_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetMethodTableForEEClass(0, out _);
        Assert.False(hr.Succeeded, "GetMethodTableForEEClass(0) should fail");
        Output?.WriteLine($"GetMethodTableForEEClass(0): hr={hr}");
    }

    [Fact]
    public void GetMethodTableForEEClass_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetMethodTableForEEClass(GarbageAddr, out _);
        Assert.False(hr.Succeeded, "GetMethodTableForEEClass(garbage) should fail");
        Output?.WriteLine($"GetMethodTableForEEClass(garbage): hr={hr}");
    }

    [Fact]
    public void GetMethodTableForEEClass_Valid()
    {
        if (SkipIfUnavailable()) return;
        ulong eeClass = GetFirstEEClass();
        if (eeClass == 0) { Output?.WriteLine("No EEClass found."); return; }

        HResult hr = Fixture.SosDac.GetMethodTableForEEClass(eeClass, out ulong mt);
        Assert.True(hr.Succeeded, $"GetMethodTableForEEClass(0x{eeClass:X}) failed: {hr}");
        Assert.True(mt != 0, "MethodTable should not be null for valid EEClass");
        Output?.WriteLine($"EEClass 0x{eeClass:X} → MT 0x{mt:X}");
    }

    [Fact]
    public void GetMethodTableForEEClass_Roundtrip()
    {
        if (SkipIfUnavailable()) return;
        ulong mt = GetFirstMethodTable();
        if (mt == 0) { Output?.WriteLine("No MethodTable found."); return; }

        HResult hr = Fixture.SosDac.GetMethodTableData(mt, out var mtData);
        Assert.True(hr.Succeeded, $"GetMethodTableData failed: {hr}");
        if (mtData.Class == 0) { Output?.WriteLine("MT has no EEClass."); return; }

        hr = Fixture.SosDac.GetMethodTableForEEClass(mtData.Class, out ulong roundtrip);
        Assert.True(hr.Succeeded, $"GetMethodTableForEEClass failed: {hr}");
        // The canonical MT for an EEClass should match our original MT
        // (unless we started with a non-canonical MT)
        Output?.WriteLine($"MT 0x{mt:X} → EEClass 0x{mtData.Class:X} → MT 0x{roundtrip:X}");
    }

    // ====================================================================
    // GetFieldDescData
    // ====================================================================

    [Fact]
    public void GetFieldDescData_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetFieldDescData(0, out _);
        Assert.False(hr.Succeeded, "GetFieldDescData(0) should fail");
        Output?.WriteLine($"GetFieldDescData(0): hr={hr}");
    }

    [Fact]
    public void GetFieldDescData_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetFieldDescData(GarbageAddr, out _);
        Assert.False(hr.Succeeded, "GetFieldDescData(garbage) should fail");
        Output?.WriteLine($"GetFieldDescData(garbage): hr={hr}");
    }

    [Fact]
    public void GetFieldDescData_Valid()
    {
        if (SkipIfUnavailable()) return;
        ulong fd = GetFirstFieldDesc();
        if (fd == 0) { Output?.WriteLine("No FieldDesc found."); return; }

        HResult hr = Fixture.SosDac.GetFieldDescData(fd, out var data);
        Assert.True(hr.Succeeded, $"GetFieldDescData(0x{fd:X}) failed: {hr}");
        Output?.WriteLine($"FieldDesc 0x{fd:X}: type={data.Type}, token=0x{data.FieldToken:X}, mt=0x{data.MTOfEnclosingClass:X}, offset={data.Offset}, static={data.IsStatic}");
    }

    [Fact]
    public void GetFieldDescData_WalkFieldList()
    {
        if (SkipIfUnavailable()) return;
        ulong fd = GetFirstFieldDesc();
        if (fd == 0) { Output?.WriteLine("No FieldDesc found."); return; }

        int count = 0;
        ulong current = fd;
        while (current != 0 && count < 100) // safety limit
        {
            HResult hr = Fixture.SosDac.GetFieldDescData(current, out var data);
            if (!hr.Succeeded)
            {
                Output?.WriteLine($"  FieldDesc 0x{current:X}: failed hr={hr}");
                break;
            }

            Output?.WriteLine($"  Field[{count}] 0x{current:X}: type={data.Type}, token=0x{data.FieldToken:X}, offset={data.Offset}");
            current = data.NextField;
            count++;
        }
        Output?.WriteLine($"Walked {count} fields");
        Assert.True(count > 0, "Expected at least one field");
    }

    // ====================================================================
    // GetFrameName
    // ====================================================================

    [Fact]
    public void GetFrameName_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;
        char[] buf = new char[256];
        HResult hr = Fixture.SosDac.GetFrameName(0, buf, out _);
        Output?.WriteLine($"GetFrameName(0): hr={hr}");
    }

    [Fact]
    public void GetFrameName_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;
        char[] buf = new char[256];
        HResult hr = Fixture.SosDac.GetFrameName(GarbageAddr, buf, out _);
        Output?.WriteLine($"GetFrameName(garbage): hr={hr}");
    }

    [Fact]
    public void GetFrameName_FromThread()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetThreadStoreData(out var store);
        Assert.True(hr.Succeeded, $"GetThreadStoreData failed: {hr}");

        ulong current = store.FirstThread;
        int count = 0;
        bool foundFrame = false;

        while (current != 0 && count < store.ThreadCount + 5)
        {
            hr = Fixture.SosDac.GetThreadData(current, out var threadData);
            if (!hr.Succeeded) { current = 0; break; }

            if (threadData.Frame != 0 && threadData.Frame != unchecked((ulong)-1))
            {
                // Try to read the vtable pointer at the frame address
                if (ReadPointer(threadData.Frame, out ulong vtable) && vtable != 0)
                {
                    char[] buf = new char[256];
                    hr = Fixture.SosDac.GetFrameName(vtable, buf, out uint needed);
                    if (hr.Succeeded && needed > 0)
                    {
                        string name = new string(buf, 0, (int)Math.Min(needed - 1, buf.Length));
                        Output?.WriteLine($"Thread 0x{current:X} frame 0x{threadData.Frame:X} vtable 0x{vtable:X}: '{name}'");
                        foundFrame = true;
                    }
                    else
                    {
                        Output?.WriteLine($"Thread 0x{current:X} frame 0x{threadData.Frame:X} vtable 0x{vtable:X}: hr={hr}");
                    }
                }
            }

            current = threadData.NextThread;
            count++;
        }

        if (!foundFrame)
            Output?.WriteLine("No thread had a resolvable frame name.");
    }

    // ====================================================================
    // GetPEFileBase
    // ====================================================================

    [Fact]
    public void GetPEFileBase_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetPEFileBase(0, out _);
        Output?.WriteLine($"GetPEFileBase(0): hr={hr}");
    }

    [Fact]
    public void GetPEFileBase_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetPEFileBase(GarbageAddr, out _);
        Output?.WriteLine($"GetPEFileBase(garbage): hr={hr}");
    }

    [Fact]
    public void GetPEFileBase_Valid()
    {
        if (SkipIfUnavailable()) return;
        ulong peFile = GetFirstPEFile();
        if (peFile == 0) { Output?.WriteLine("No PE file found."); return; }

        HResult hr = Fixture.SosDac.GetPEFileBase(peFile, out ulong fileBase);
        // May or may not succeed depending on the module type
        Output?.WriteLine($"GetPEFileBase(0x{peFile:X}): hr={hr}, base=0x{fileBase:X}");
    }

    // ====================================================================
    // GetPEFileName
    // ====================================================================

    [Fact]
    public void GetPEFileName_ZeroAddr()
    {
        if (SkipIfUnavailable()) return;
        char[] buf = new char[256];
        HResult hr = Fixture.SosDac.GetPEFileName(0, buf, out _);
        Output?.WriteLine($"GetPEFileName(0): hr={hr}");
    }

    [Fact]
    public void GetPEFileName_GarbageAddr()
    {
        if (SkipIfUnavailable()) return;
        char[] buf = new char[256];
        HResult hr = Fixture.SosDac.GetPEFileName(GarbageAddr, buf, out _);
        Output?.WriteLine($"GetPEFileName(garbage): hr={hr}");
    }

    [Fact]
    public void GetPEFileName_Valid()
    {
        if (SkipIfUnavailable()) return;
        ulong peFile = GetFirstPEFile();
        if (peFile == 0) { Output?.WriteLine("No PE file found."); return; }

        char[] buf = new char[512];
        HResult hr = Fixture.SosDac.GetPEFileName(peFile, buf, out uint needed);
        if (hr.Succeeded && needed > 0)
        {
            string name = new string(buf, 0, (int)Math.Min(needed - 1, buf.Length));
            Output?.WriteLine($"PEFile 0x{peFile:X} name: '{name}'");
        }
        else
        {
            Output?.WriteLine($"GetPEFileName(0x{peFile:X}): hr={hr}, needed={needed}");
        }
    }

    [Fact]
    public void GetPEFileName_SmallBuffer()
    {
        if (SkipIfUnavailable()) return;
        ulong peFile = GetFirstPEFile();
        if (peFile == 0) { Output?.WriteLine("No PE file found."); return; }

        char[] buf = new char[1];
        HResult hr = Fixture.SosDac.GetPEFileName(peFile, buf, out uint needed);
        Output?.WriteLine($"GetPEFileName(small buf): hr={hr}, needed={needed}");
    }

    // ====================================================================
    // End-to-end: walk MethodTables from modules, get field data
    // ====================================================================

    [Fact]
    public void WalkMethodTables_GetFields()
    {
        if (SkipIfUnavailable()) return;
        ulong module = GetFirstModule();
        if (module == 0) { Output?.WriteLine("No module found."); return; }

        int mtsFound = 0;
        int fieldsFound = 0;

        // Probe method tokens to discover unique MethodTables
        HashSet<ulong> seenMTs = new();
        for (uint i = 1; i <= 50; i++)
        {
            uint token = 0x06000000 | i;
            HResult hr = Fixture.SosDac.GetMethodDescFromToken(module, token, out ulong md);
            if (!hr.Succeeded || md == 0) continue;

            hr = Fixture.SosDac.GetMethodDescData(md, 0, out var mdData);
            if (!hr.Succeeded || mdData.MethodTablePtr == 0) continue;

            if (!seenMTs.Add(mdData.MethodTablePtr)) continue;
            mtsFound++;

            // Get MT data
            hr = Fixture.SosDac.GetMethodTableData(mdData.MethodTablePtr, out var mtData);
            if (!hr.Succeeded) continue;

            // Get MT name
            char[] nameBuf = new char[512];
            Fixture.SosDac.GetMethodTableName(mdData.MethodTablePtr, nameBuf, out uint nameNeeded);
            string mtName = nameNeeded > 0
                ? new string(nameBuf, 0, (int)Math.Min(nameNeeded - 1, nameBuf.Length))
                : "<unnamed>";

            // Get field data
            hr = Fixture.SosDac.GetMethodTableFieldData(mdData.MethodTablePtr, out var fieldData);
            if (hr.Succeeded && fieldData.FirstField != 0)
            {
                int fieldCount = 0;
                ulong currentField = fieldData.FirstField;
                while (currentField != 0 && fieldCount < 200)
                {
                    hr = Fixture.SosDac.GetFieldDescData(currentField, out var fd);
                    if (!hr.Succeeded) break;
                    fieldCount++;
                    fieldsFound++;
                    currentField = fd.NextField;
                }
                Output?.WriteLine($"  MT '{mtName}': {fieldData.NumInstanceFields} instance + {fieldData.NumStaticFields} static fields (walked {fieldCount})");
            }
            else
            {
                Output?.WriteLine($"  MT '{mtName}': no field data (hr={hr})");
            }
        }

        Output?.WriteLine($"Walk: {mtsFound} unique MTs, {fieldsFound} total fields walked");
        Assert.True(mtsFound > 0, "Expected to find at least one MethodTable");
    }

    [Fact]
    public void WalkUsefulGlobals_MethodTables()
    {
        if (SkipIfUnavailable()) return;
        HResult hr = Fixture.SosDac.GetUsefulGlobals(out var globals);
        Assert.True(hr.Succeeded, $"GetUsefulGlobals failed: {hr}");

        var knownMTs = new (string name, ulong addr)[]
        {
            ("System.Array", globals.ArrayMethodTable),
            ("System.String", globals.StringMethodTable),
            ("System.Object", globals.ObjectMethodTable),
            ("System.Exception", globals.ExceptionMethodTable),
            ("Free", globals.FreeMethodTable),
        };

        foreach (var (name, addr) in knownMTs)
        {
            if (addr == 0)
            {
                Output?.WriteLine($"  {name}: null");
                continue;
            }

            hr = Fixture.SosDac.GetMethodTableData(addr, out var data);
            char[] buf = new char[512];
            Fixture.SosDac.GetMethodTableName(addr, buf, out uint needed);
            string resolved = needed > 0 ? new string(buf, 0, (int)Math.Min(needed - 1, buf.Length)) : "<unknown>";

            Output?.WriteLine($"  {name} (0x{addr:X}): resolved='{resolved}', baseSize={data.BaseSize}, methods={data.NumMethods}");
        }
    }
}
