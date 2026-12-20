#if __LINUX__
namespace Task.Monitor.System.Services.Network;

public partial class NetworkService
{
    private const string InterfaceCounters        = "/proc/net/dev";
    private const string InterfaceCountersFailure = "not implemented on Linux";

    // TODO: Linux - byte and packet counters per interface from /proc/net/dev or
    // /sys/class/net/<if>/statistics, keyed by ifindex.
    private static bool TryReadInterfaces(Dictionary<ulong, InterfaceSample> samples) => false;
}
#endif
