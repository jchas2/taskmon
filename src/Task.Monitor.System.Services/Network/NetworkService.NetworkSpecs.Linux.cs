#if __LINUX__
namespace Task.Monitor.System.Services.Network;

public partial class NetworkService
{
    // TODO: Linux - adapters from /sys/class/net (type, operstate, speed) and their addresses.
    private NetworkSpecs? OnStartNetworkSpecs() => new();
}
#endif
