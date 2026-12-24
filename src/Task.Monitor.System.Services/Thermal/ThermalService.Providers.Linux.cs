#if __LINUX__
using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.Thermal;

public partial class ThermalService
{
    // TODO: Linux - sensors from /sys/class/hwmon and /sys/class/thermal.
    // TODO: Linux - GPU temperatures, keyed by the GpuDevice's AdapterLuid (PciAddress.ToLuid()):
    // amdgpu, i915 and xe hwmon temp*_input under the device's hwmon folder, and NVML
    // nvmlDeviceGetTemperature for NVIDIA.
    private partial IEnumerable<IReadingProvider<ThermalSensor>> CreateProviders() => [];
}
#endif
