#if __LINUX__
namespace Task.Monitor.System.Services.DiskSpace;

public static partial class ScanRootProvider
{
    // TODO: Linux - hide pseudo and system mounts (proc, sysfs, tmpfs, snap squashfs).
    internal static bool IsHidden(string rootPath) => false;
}
#endif
