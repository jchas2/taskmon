#if __LINUX__
using System.Diagnostics;
using System.Globalization;
using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.Thermal.Providers.Linux;

// Intel's thermal throttle counters as thermal pressure. Each counts the milliseconds a core, or a
// package, has spent slowed by the CPU itself to stay under its temperature limit. They give time,
// not how far the speed dropped, so the share of the last few seconds spent throttled sets a level,
// as macOS reports its own: Nominal with none, Moderate for part of the time and Heavy for most of
// it. AMD and other CPUs have no such counters, and so no pressure.
internal sealed class ThrottleMonitor
{
    internal const string SysCpu = "/sys/devices/system/cpu";

    // Throttled for half the time or more is Heavy.
    private const double HeavyShare = 0.5;

    // The share is taken over this long, so one quiet cycle in a hot spell doesn't flicker to Nominal.
    private const double WindowSeconds = 5.0;

    private readonly List<(long Timestamp, long[] Totals)> samples = [];

    private byte[]       buffer   = new byte[32];
    private List<string> counters = [];

    public int Count => counters.Count;

    // The N of a cpuN folder, or -1 for any other folder, such as cpufreq.
    private static int CpuNumber(string name) =>
        name.StartsWith("cpu", StringComparison.Ordinal) &&
        int.TryParse(
            name.AsSpan(3),
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out int number)
            ? number
            : -1;

    // Every CPU's core counter, and one package counter per package, as each CPU repeats its own
    // package's. A CPU taken offline loses its folder until it's back.
    internal static List<string> ListCounters(string root)
    {
        List<string>    found    = [];
        HashSet<string> packages = new(StringComparer.Ordinal);

        IEnumerable<(int Number, string Folder)> cpus = SysFs.ListEntries(root)
            .Select(folder => (Number: CpuNumber(Path.GetFileName(folder)), Folder: folder))
            .Where(cpu => cpu.Number >= 0)
            .OrderBy(cpu => cpu.Number);

        foreach ((_, string folder) in cpus) {
            string throttle = Path.Combine(folder, "thermal_throttle");
            string core     = Path.Combine(throttle, "core_throttle_total_time_ms");
            string package  = Path.Combine(throttle, "package_throttle_total_time_ms");

            if (File.Exists(core)) {
                found.Add(core);
            }

            if (File.Exists(package) &&
                packages.Add(SysFs.ReadText(Path.Combine(folder, "topology", "physical_package_id")) ?? folder)) {

                found.Add(package);
            }
        }

        return found;
    }

    // Null until two reads are apart, and where no counter can be read.
    public ThermalPressure? Read(long timestamp)
    {
        if (counters.Count == 0) {
            return null;
        }

        long[] totals = new long[counters.Count];

        for (int i = 0; i < counters.Count; i++) {
            totals[i] = ProcFs.ReadNumber(counters[i], ref buffer) ?? -1;
        }

        samples.Add((timestamp, totals));

        // The share runs from the newest read that is at least the window old.
        while (samples.Count > 2 && Stopwatch.GetElapsedTime(samples[1].Timestamp, timestamp).TotalSeconds >= WindowSeconds) {
            samples.RemoveAt(0);
        }

        (long startTimestamp, long[] start) = samples[0];
        double elapsedMs                    = Stopwatch.GetElapsedTime(startTimestamp, timestamp).TotalMilliseconds;

        if (elapsedMs <= 0) {
            return null;
        }

        double? share = null;

        for (int i = 0; i < totals.Length; i++) {
            if (totals[i] >= 0 && start[i] >= 0) {
                share = Math.Max(share ?? 0, Math.Max(0, totals[i] - start[i]) / elapsedMs);
            }
        }

        return share is { } throttled ? ToPressure(Math.Min(throttled, 1.0)) : null;
    }

    public void Reset()
    {
        counters = [];
        samples.Clear();
    }

    // The counters are listed again each time ThermalService probes its providers; a change of
    // list starts the share again.
    public void SetCounters(List<string> found)
    {
        if (found.SequenceEqual(counters, StringComparer.Ordinal)) {
            return;
        }

        counters = found;
        samples.Clear();
    }

    internal static ThermalPressure ToPressure(double share) => share switch {
        <= 0         => ThermalPressure.Nominal,
        < HeavyShare => ThermalPressure.Moderate,
                   _ => ThermalPressure.Heavy
    };
}
#endif
