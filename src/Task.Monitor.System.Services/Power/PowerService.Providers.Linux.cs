#if __LINUX__
using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.Power;

public partial class PowerService
{
    // TODO: Linux - RAPL energy counters from /sys/class/powercap and batteries from
    // /sys/class/power_supply.
    private partial IEnumerable<IReadingProvider<PowerReading>> CreateProviders() => [];

    private partial List<PowerReading> SelectReadings(List<PowerReading> readings) => readings;
}
#endif
