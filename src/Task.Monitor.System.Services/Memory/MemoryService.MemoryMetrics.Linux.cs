#if __LINUX__
namespace Task.Monitor.System.Services.Memory;

public partial class MemoryService
{
    // TODO: Linux - zswap and zram use from /sys/kernel/debug/zswap and /sys/block/zram*/mm_stat.
    private void OnDoWorkMemoryCompressionMetrics(MemoryInfo memoryInfo) { }

    // TODO: Linux - totals, available, cached and swap from /proc/meminfo, and paging from /proc/vmstat.
    private void OnDoWorkMemoryMetrics(MemoryInfo memoryInfo) { }

    // TODO: Linux - memory pressure from /proc/pressure/memory (PSI).
    private void OnDoWorkPressureMetrics(MemoryInfo memoryInfo) { }
}
#endif
