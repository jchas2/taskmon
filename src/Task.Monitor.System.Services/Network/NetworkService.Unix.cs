#if __UNIX__
using System.Net;

namespace Task.Monitor.System.Services.Network;

public partial class NetworkService
{
    // Primary adapter first, then by interface index.
    internal static int CompareAdapters(NetworkDevice left, NetworkDevice right) =>
        left.IsPrimary != right.IsPrimary
            ? left.IsPrimary ? -1 : 1
            : left.InterfaceIndex.CompareTo(right.InterfaceIndex);

    internal static bool IsVisibleAdapter(
        bool                     isUp,
        bool                     isLoopback,
        bool                     isPeerLink,
        bool                     isPhysicalType,
        IReadOnlyList<IPAddress> addresses) =>
        isUp &&
        !isLoopback &&
        !isPeerLink &&
        (NetworkDeviceParser.HasRoutableAddress(addresses) || (isPhysicalType && addresses.Count > 0));
}
#endif
