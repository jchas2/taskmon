#if __LINUX__
namespace Task.Monitor.System.Services.Cpu;

public partial class CpuService
{
    // TODO: Linux - per-core user, nice, system and idle ticks from /proc/stat.
    private void OnDoWorkCpuCore(CpuInfo cpuInfo) { }

    // TODO: Linux - aggregate user, kernel and idle time from the /proc/stat deltas.
    private void OnDoWorkCpuMetrics(CpuInfo cpuInfo) { }

    // TODO: Linux - run queue per core from /proc/loadavg, or CPU pressure from /proc/pressure/cpu.
    private void OnDoWorkPressureMetrics(CpuInfo cpuInfo) { }

    private void OnStartCpuCore() { }

    private void OnStopCpuCore() { }
}
#endif
