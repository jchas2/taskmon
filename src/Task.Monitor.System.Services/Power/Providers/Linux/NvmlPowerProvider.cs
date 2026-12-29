#if __LINUX__
using Task.Monitor.System.Native;
using Task.Monitor.System.Services.Common;
using Task.Monitor.System.Services.Gpu;

namespace Task.Monitor.System.Services.Power.Providers.Linux;

internal sealed class NvmlPowerProvider(Func<IReadOnlyList<GpuDevice>> getGpus) : IReadingProvider<PowerReading>
{
    private byte[]       buffer = new byte[32];
    private NvmlSession? nvml;

    public string Diagnostic { get; private set; } = string.Empty;

    public void Dispose()
    {
        nvml?.Dispose();
        nvml = null;
    }

    public string Name => "NVML";

    public IEnumerable<PowerReading> Read()
    {
        foreach (NvmlGpu gpu in nvml?.Gpus ?? []) {
            if (Hwmon.IsSuspended(gpu.DevicePath, ref buffer) || !NvmlLibrary.TryGetPowerWatts(gpu.Handle, out double watts)) {
                continue;
            }

            yield return new PowerReading {
                Component   = PowerComponent.Gpu,
                ComponentId = gpu.GpuId,
                Rail        = PowerRails.Gpu,
                Watts       = watts,
                Source      = PowerSource.Nvml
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
