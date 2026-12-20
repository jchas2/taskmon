#if __LINUX__
namespace Task.Monitor.System.Services.Disk;

public partial class DiskService
{
    // TODO: Linux - block devices from /sys/block and their mounted volumes from /proc/self/mountinfo.
    private void OnStartDiskSpecs(DiskSpecs specs) { }
}
#endif
