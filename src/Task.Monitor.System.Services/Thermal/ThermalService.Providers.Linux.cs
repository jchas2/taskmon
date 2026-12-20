#if __LINUX__
using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.Thermal;

public partial class ThermalService
{
    // TODO: Linux - sensors from /sys/class/hwmon and /sys/class/thermal.
    private partial IEnumerable<IReadingProvider<ThermalSensor>> CreateProviders() => [];
}
#endif
