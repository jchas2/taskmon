#if __LINUX__
namespace Task.Monitor.System.Services.Disk;

public partial class DiskService
{
    // TODO: Linux - read and write counters per block device from /proc/diskstats.
    private void OnDoWorkDiskMetrics(DiskInfo diskInfo) { }

    private void OnStopDiskMetrics() { }
}
#endif
