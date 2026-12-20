#if __LINUX__
namespace Task.Monitor.System.Services;

public sealed partial class DeviceChangeNotifier
{
    // TODO: Linux - watch udev over netlink (NETLINK_KOBJECT_UEVENT) for block, net and drm
    // devices, and raise DeviceChanged for each.
    partial void OnStartPlatform() { }

    partial void OnStopPlatform() { }
}
#endif
