#if __LINUX__
namespace Task.Monitor.System.Services.Drivers;

internal static partial class DriverLookup
{
    // TODO: Linux - loaded kernel modules from /proc/modules and /sys/module.
    internal static List<DriverInfo> GetDrivers() => [];
}
#endif
