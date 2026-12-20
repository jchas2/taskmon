#if __LINUX__
using Task.Monitor.System.Services.Disk;

namespace Task.Monitor.System.Services.Health;

public partial class HealthService
{
    private static bool CanDetectHungApps => false;

    // TODO: Linux - the "ro" option of the volume's entry in /proc/self/mountinfo.
    internal static bool IsReadOnlyVolume(string name) => false;

    // TODO: Linux - SMART and NVMe health logs, as on Windows.
    private static IReadOnlyList<DriveHealth> ReadDrives(DiskInfo? disks) => [];

    private static IReadOnlyCollection<int> ReadHungProcessIds() => [];

    // TODO: Linux - crashes from systemd-coredump (coredumpctl) and the journal.
    private static IReadOnlyList<HealthReport> ReadReports(int lookbackHours, int limit) => [];
}
#endif
