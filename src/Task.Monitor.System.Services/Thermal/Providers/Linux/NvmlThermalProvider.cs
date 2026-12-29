#if __LINUX__
using Task.Monitor.Interop.Linux;
using Task.Monitor.System.Native;
using Task.Monitor.System.Services.Common;
using Task.Monitor.System.Services.Gpu;

namespace Task.Monitor.System.Services.Thermal.Providers.Linux;

// NVIDIA GPU temperatures from NVML. 
internal sealed class NvmlThermalProvider(Func<IReadOnlyList<GpuDevice>> getGpus) : IReadingProvider<ThermalSensor>
{
    private readonly Dictionary<nint, (double? Warning, double? Critical)> limits = new();

    private byte[]       buffer = new byte[32];
    private NvmlSession? nvml;

    public string Diagnostic { get; private set; } = string.Empty;

    public void Dispose()
    {
        nvml?.Dispose();
        nvml = null;
    }

    public string Name => "NVML";

    public IEnumerable<ThermalSensor> Read()
    {
        foreach (NvmlGpu gpu in nvml?.Gpus ?? []) {
            // Don't wake suspended GPUs.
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
        nvml       = NvmlSession.Open(getGpus(), out string diagnostic);
        Diagnostic = diagnostic;

        return nvml != null;
    }
}
#endif
