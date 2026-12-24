#if __LINUX__
using Task.Monitor.System.Services.Common;
using Task.Monitor.System.Services.Disk;

namespace Task.Monitor.System.Services.Health;

public partial class HealthService
{
    private static bool CanDetectHungApps => false;

    internal static bool IsReadOnlyMount(IEnumerable<string> mountInfoLines, string mountPoint) =>
        MountInfo.Find(MountInfo.Parse(mountInfoLines), mountPoint) is { IsReadOnly: true };

    // Snap packages are mounted read-only and always 100% full, so they must not count as full volumes.
    internal static bool IsReadOnlyVolume(string name) =>
        MountInfo.Find(MountInfo.Read(), name) is { IsReadOnly: true };

    // TODO: Linux - SMART and NVMe health logs, as on Windows.
    private static IReadOnlyList<DriveHealth> ReadDrives(DiskInfo? disks) => [];

    private static IReadOnlyCollection<int> ReadHungProcessIds() => [];

    // TODO: Linux - crashes from systemd-coredump (coredumpctl) and the journal.
    private static IReadOnlyList<HealthReport> ReadReports(int lookbackHours, int limit) => [];
}
#endif
