#if __LINUX__
namespace Task.Monitor.System.Services.Cpu;

public partial class CpuService
{
    // TODO: Linux - "model name" from /proc/cpuinfo.
    private static string GetCpuNameInternal() => string.Empty;

    // TODO: Linux - sockets, frequencies and caches from /sys/devices/system/cpu, and hybrid core
    // types from /sys/devices/cpu_core and /sys/devices/cpu_atom.
    private void OnStartCpuSpecs(ref CpuSpecs specs)
    {
        specs.CpuCores   = (ulong)Environment.ProcessorCount;
        specs.CpuSockets = 1;
        specs.CpuName    = GetCpuNameInternal();
    }
}
#endif
