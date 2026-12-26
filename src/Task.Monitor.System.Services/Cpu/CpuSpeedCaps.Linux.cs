#if __LINUX__
using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.Cpu;

// The share of its top speed that Linux lets the CPU run at, as Windows' "% Performance Limit"
// reports it. The caps are each cpufreq policy's top speed, which a power profile, the user or the
// kernel's thermal cooling lowers, and intel_pstate's own cap on all of them. The CPU's hardware
// throttling isn't a cap Linux sets: ThermalService reports that as thermal pressure.
internal sealed class CpuSpeedCaps
{
    internal const string SysCpu = "/sys/devices/system/cpu";

    private byte[]                                                   buffer   = new byte[32];
    private string?                                                  intelCap;
    private List<(string MaxPath, string HardwareMaxPath, int Cpus)> policies = [];

    public int Count => policies.Count;

    // Each policy's cpufreq folder, with the number of online CPUs it covers, and intel_pstate's cap
    // if the driver has one. Listed again as CpuService rescans, as CPUs come and go.
    public void List(string root = SysCpu)
    {
        List<(string MaxPath, string HardwareMaxPath, int Cpus)> found = [];

        foreach (string folder in SysFs.ListEntries(Path.Combine(root, "cpufreq")).Order(StringComparer.Ordinal)) {
            if (!Path.GetFileName(folder).StartsWith("policy", StringComparison.Ordinal)) {
                continue;
            }

            int cpus = SysFs.ReadText(Path.Combine(folder, "affected_cpus"))?.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length ?? 0;

            if (cpus > 0) {
                found.Add((Path.Combine(folder, "scaling_max_freq"), Path.Combine(folder, "cpuinfo_max_freq"), cpus));
            }
        }

        string cap = Path.Combine(root, "intel_pstate", "max_perf_pct");

        policies = found;
        intelCap = File.Exists(cap) ? cap : null;
    }

    // The caps averaged over the CPUs, so capping half of them at 50% leaves the CPU 75% of its
    // speed. Null where cpufreq has no policies, as in most virtual machines.
    public double? Read()
    {
        double intelPercent = intelCap is not null && ProcFs.ReadNumber(intelCap, ref buffer) is { } percent and > 0
            ? Math.Min(percent, 100)
            : 100;

        double total = 0;
        int    cpus  = 0;

        foreach ((string maxPath, string hardwareMaxPath, int policyCpus) in policies) {
            if (ProcFs.ReadNumber(maxPath, ref buffer) is { } max &&
                ProcFs.ReadNumber(hardwareMaxPath, ref buffer) is { } hardwareMax and > 0) {

                total += Math.Min(Math.Clamp(max * 100.0 / hardwareMax, 0, 100), intelPercent) * policyCpus;
                cpus  += policyCpus;
            }
        }

        return cpus > 0 ? total / cpus : null;
    }
}
#endif
