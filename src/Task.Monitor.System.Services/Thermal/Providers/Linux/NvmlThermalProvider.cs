#if __LINUX__
using Task.Monitor.Interop.Linux;
using Task.Monitor.System.Native;
using Task.Monitor.System.Services.Common;
using Task.Monitor.System.Services.Gpu;

namespace Task.Monitor.System.Services.Thermal.Providers.Linux;

// NVIDIA GPU temperatures from NVML, loaded only when GpuService has found an NVIDIA GPU. NVML
// wakes a runtime-suspended GPU to answer, so a sleeping one is left out.
internal sealed class NvmlThermalProvider(Func<IReadOnlyList<GpuDevice>> getGpus) : IReadingProvider<ThermalSensor>
{
    private const uint   NvidiaVendorId = 0x10DE;
    private const string SysBusPci      = "/sys/bus/pci/devices";

    private readonly List<NvmlGpu> gpus = [];

    // The slowdown threshold, where the GPU starts to throttle, warns; the shutdown one is
    // critical. They're read the first time the GPU is awake.
    private readonly Dictionary<nint, (double? Warning, double? Critical)> limits = new();

    private byte[] buffer = new byte[32];
    private bool   initialised;

    private sealed record NvmlGpu(nint Handle, string GpuId, string DevicePath);

    public string Diagnostic { get; private set; } = string.Empty;

    public void Dispose()
    {
        if (initialised) {
            NvmlLibrary.Shutdown();
            initialised = false;
        }
    }

    public string Name => "NVML";

    public IEnumerable<ThermalSensor> Read()
    {
        foreach (NvmlGpu gpu in gpus) {
            if (Hwmon.IsSuspended(gpu.DevicePath, ref buffer) || !NvmlLibrary.TryGetTemperature(gpu.Handle, out double celsius)) {
                continue;
            }

            if (!limits.TryGetValue(gpu.Handle, out (double? Warning, double? Critical) limit)) {
                limit = (
                    NvmlLibrary.GetTemperatureThreshold(gpu.Handle, Nvml.TemperatureThresholdSlowdown),
                    NvmlLibrary.GetTemperatureThreshold(gpu.Handle, Nvml.TemperatureThresholdShutdown));

                limits[gpu.Handle] = limit;
            }

            yield return new ThermalSensor {
                Component       = ThermalComponent.Gpu,
                ComponentId     = gpu.GpuId,
                SensorName      = "GPU",
                Celsius         = celsius,
                WarningCelsius  = limit.Warning,
                CriticalCelsius = limit.Critical,
                Source          = ThermalSource.Nvml
            };
        }
    }

    public bool TryInitialise()
    {
        if (!getGpus().Any(gpu => gpu.VendorId == NvidiaVendorId)) {
            Diagnostic = "NOT FOUND, no NVIDIA GPU";
            return false;
        }

        initialised = NvmlLibrary.Initialize(out string diagnostic);

        if (!initialised) {
            Diagnostic = diagnostic;
            return false;
        }

        foreach ((PciAddress address, nint handle) in NvmlDevices.List(out _)) {
            gpus.Add(new NvmlGpu(handle, address.ToLuid().ToString(), Path.Combine(SysBusPci, address.ToString())));
        }

        if (gpus.Count == 0) {
            Diagnostic = "NOT FOUND, NVML lists no GPU on PCI";
            return false;
        }

        return true;
    }
}
#endif
