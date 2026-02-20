using System.Runtime.InteropServices;

namespace DacInterop;

/// <summary>
/// Loads libmscordaccore.so and creates DAC interface wrappers via CLRDataCreateInstance.
/// Owns the native library handle and all COM interface pointers.
/// </summary>
public sealed unsafe class DacLoader : IDisposable
{
    private IntPtr _libraryHandle;
    private bool _disposed;

    /// <summary>The IXCLRDataProcess wrapper (primary DAC interface).</summary>
    public ClrDataProcess Process { get; }

    /// <summary>ISOSDacInterface wrapper (may be null if QI fails).</summary>
    public SosDac? SosDac { get; }

    private DacLoader(IntPtr libraryHandle, ClrDataProcess process, SosDac? sosDac)
    {
        _libraryHandle = libraryHandle;
        Process = process;
        SosDac = sosDac;
    }

    /// <summary>
    /// Loads the DAC from <paramref name="dacPath"/> and creates an IXCLRDataProcess
    /// backed by the given <paramref name="dataTarget"/>.
    /// </summary>
    /// <param name="dacPath">Path to libmscordaccore.so.</param>
    /// <param name="dataTarget">DataTarget providing memory and thread context to the DAC.</param>
    /// <returns>A DacLoader owning all resources.</returns>
    public static DacLoader Create(string dacPath, DataTarget dataTarget)
    {
        ArgumentNullException.ThrowIfNull(dacPath);
        ArgumentNullException.ThrowIfNull(dataTarget);

        if (!File.Exists(dacPath))
            throw new FileNotFoundException($"DAC library not found: {dacPath}", dacPath);

        // Load the native library
        IntPtr lib = NativeLibrary.Load(dacPath);
        try
        {
            // Initialize the DAC's PAL if present (Linux DAC needs this)
            InitializeDacPal(lib);

            // Get CLRDataCreateInstance export
            if (!NativeLibrary.TryGetExport(lib, "CLRDataCreateInstance", out IntPtr createAddr))
                throw new InvalidOperationException("CLRDataCreateInstance export not found in DAC library.");

            var createInstance = (delegate* unmanaged[Stdcall]<in Guid, IntPtr, out IntPtr, int>)createAddr;

            // Create the COM-callable DataTarget and call CLRDataCreateInstance
            IntPtr pDataTarget = dataTarget.CreateComCallable();
            try
            {
                Guid clrDataProcessIid = ClrDataProcess.IID;
                int hr = createInstance(clrDataProcessIid, pDataTarget, out IntPtr pProcess);
                if (hr != HResult.S_OK)
                    throw new InvalidOperationException($"CLRDataCreateInstance failed: hr=0x{hr:X8}");

                // Wrap the returned IXCLRDataProcess pointer (takes ownership)
                var process = new ClrDataProcess(pProcess);

                // QI for ISOSDacInterface — the primary SOS diagnostic interface
                SosDac? sosDac = null;
                IntPtr pSosDac = process.QueryInterface(DacInterop.SosDac.IID);
                if (pSosDac != IntPtr.Zero)
                    sosDac = new SosDac(pSosDac);

                return new DacLoader(lib, process, sosDac);
            }
            finally
            {
                // Release our reference to the data target COM wrapper.
                // The DAC holds its own AddRef'd reference.
                ComHelpers.Release(pDataTarget);
            }
        }
        catch
        {
            NativeLibrary.Free(lib);
            throw;
        }
    }

    /// <summary>
    /// Calls DAC_PAL_InitializeDLL (or PAL_InitializeDLL) + DllMain if they exist.
    /// The Linux DAC requires this initialization before CLRDataCreateInstance.
    /// </summary>
    private static void InitializeDacPal(IntPtr lib)
    {
        bool hasInit = NativeLibrary.TryGetExport(lib, "DAC_PAL_InitializeDLL", out IntPtr initAddr);
        if (!hasInit)
            NativeLibrary.TryGetExport(lib, "PAL_InitializeDLL", out initAddr);

        if (initAddr != IntPtr.Zero)
        {
            if (!NativeLibrary.TryGetExport(lib, "DllMain", out IntPtr dllMain))
                throw new InvalidOperationException("DAC has PAL_InitializeDLL but no DllMain export.");

            // DllMain(hInstance, DLL_PROCESS_ATTACH=1, reserved=NULL)
            var main = (delegate* unmanaged[Stdcall]<IntPtr, int, IntPtr, int>)dllMain;
            main(lib, 1, IntPtr.Zero);
        }
    }

    /// <summary>
    /// Attempts to QueryInterface the DAC's IXCLRDataProcess for an arbitrary interface.
    /// Returns IntPtr.Zero if the interface is not supported.
    /// </summary>
    public IntPtr QueryInterface(in Guid iid)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        return Process.QueryInterface(iid);
    }

    public void Dispose()
    {
        if (!_disposed)
        {
            _disposed = true;
            SosDac?.Dispose();
            Process.Dispose();

            // Do NOT free the library — the DAC has internal state tied to the
            // process lifetime. Freeing it can corrupt memory. Same as ClrMD's
            // suppressFree logic for non-Windows.
        }
    }
}
