#if __LINUX__
using System.Globalization;

namespace Task.Monitor.System.Services.Cpu;

public partial class CpuService
{
    private const string KvmPath               = "/dev/kvm";
    private const string CpuInfoPath           = "/proc/cpuinfo";
    private const double KilohertzPerMegahertz = 1000.0;
    private const string SysCpu                = "/sys/devices/system/cpu";
    private const string SysDevices            = "/sys/devices";

    private static string GetCpuNameInternal() => ReadCpuName(CpuInfoPath);

    private static double MaxFrequencyMhz(IEnumerable<string> processors) =>
        processors
            .Select(static processor => ReadKilohertz(Path.Combine(processor, "cpufreq", "cpuinfo_max_freq")) ?? 0)
            .DefaultIfEmpty(0)
            .Max() / KilohertzPerMegahertz;

    private void OnStartCpuSpecs(ref CpuSpecs specs)
    {
        specs.CpuCores   = (ulong)Environment.ProcessorCount;
        specs.CpuSockets = 1;
        specs.CpuName    = GetCpuNameInternal();

        specs.CpuVirtualizationFirmwareEnabled = ReadVirtualizationEnabled(CpuInfoPath, KvmPath);

        ReadSysfsSpecs(ref specs, SysCpu, SysDevices);
    }

    // A cache size as sysfs writes it: "48K", or a plain number of bytes.
    internal static ulong ParseCacheSize(string size)
    {
        ulong scale = size.EndsWith('K') ? 1024UL
            : size.EndsWith('M') ? 1024UL * 1024
            : size.EndsWith('G') ? 1024UL * 1024 * 1024
            : 1;

        string digits = scale == 1 ? size : size[..^1];

        return ulong.TryParse(
            digits,
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out ulong value) ? value * scale : 0;
    }

    // The CPU numbers in a kernel cpu list such as "0-3,8,10-11".
    internal static List<int> ParseCpuList(string list)
    {
        List<int> cpus = [];

        foreach (string range in list.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) {
            int    dash  = range.IndexOf('-');
            string first = dash < 0 ? range : range[..dash];
            string last  = dash < 0 ? range : range[(dash + 1)..];

            if (int.TryParse(
                first,
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out int start) &&
                int.TryParse(
                    last,
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out int end)) {

                for (int cpu = start; cpu <= end; cpu++) {
                    cpus.Add(cpu);
                }
            }
        }

        return cpus;
    }

    // The processor directories, cpu0 to cpuN, of /sys/devices/system/cpu.
    private static IEnumerable<string> ProcessorDirectories(string sysCpu)
    {
        if (!Directory.Exists(sysCpu)) {
            return [];
        }

        return Directory.EnumerateDirectories(sysCpu, "cpu*")
            .Where(static path => Path.GetFileName(path).AsSpan(3) is { Length: > 0 } number &&
                                  !number.ContainsAnyExceptInRange('0', '9'));
    }

    // A cache shared by several processors, an L3 above all, is listed under each of them. Each
    // distinct cache counts once, as Windows counts them.
    private static void ReadCaches(ref CpuSpecs specs, IEnumerable<string> processors)
    {
        HashSet<string> seen = new(StringComparer.Ordinal);

        foreach (string processor in processors) {
            string cacheDirectory = Path.Combine(processor, "cache");

            if (!Directory.Exists(cacheDirectory)) {
                continue;
            }

            foreach (string index in Directory.EnumerateDirectories(cacheDirectory, "index*")) {
                string? level  = ReadText(Path.Combine(index, "level"));
                string? type   = ReadText(Path.Combine(index, "type"));
                string? size   = ReadText(Path.Combine(index, "size"));
                string? shared = ReadText(Path.Combine(index, "shared_cpu_list"));

                if (level == null || size == null || !seen.Add($"{level}/{type}/{shared ?? processor}")) {
                    continue;
                }

                ulong bytes = ParseCacheSize(size);

                switch (level) {
                    case "1": specs.CpuL1CacheBytes += bytes; break;
                    case "2": specs.CpuL2CacheBytes += bytes; break;
                    default:  specs.CpuL3CacheBytes += bytes; break; // Any L4 joins L3, as on Windows.
                }
            }
        }
    }

    internal static string ReadCpuName(string cpuInfoPath)
    {
        // x86 has a "model name" line. ARM has none, only part numbers.
        const string ModelName = "model name";

        try {
            foreach (string line in File.ReadLines(cpuInfoPath)) {
                int colon = line.IndexOf(':');

                if (colon > 0 && line.AsSpan(0, colon).Trim().SequenceEqual(ModelName)) {
                    return line[(colon + 1)..].Trim();
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            return string.Empty;
        }

        return string.Empty;
    }

    // Hybrid Intel processors list their performance and efficiency cores as two PMUs.
    private static void ReadHybridCores(ref CpuSpecs specs, string sysCpu, string sysDevices)
    {
        string? performance = ReadText(Path.Combine(sysDevices, "cpu_core", "cpus"));
        string? efficiency  = ReadText(Path.Combine(sysDevices, "cpu_atom", "cpus"));

        if (performance == null || efficiency == null) {
            return;
        }

        List<int> performanceCpus = ParseCpuList(performance);
        List<int> efficiencyCpus  = ParseCpuList(efficiency);

        specs.CpuPerformanceCores     = (ulong)performanceCpus.Count;
        specs.CpuEfficiencyCores      = (ulong)efficiencyCpus.Count;
        specs.CpuPerformanceFrequency = MaxFrequencyMhz(performanceCpus.Select(cpu => Path.Combine(sysCpu, $"cpu{cpu}")));
        specs.CpuEfficiencyFrequency  = MaxFrequencyMhz(efficiencyCpus.Select(cpu => Path.Combine(sysCpu, $"cpu{cpu}")));
    }

    private static double? ReadKilohertz(string path) =>
        ReadText(path) is { } text && double.TryParse(
            text,
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out double khz) && khz > 0
            ? khz
            : null;

    // Base frequency, sockets, caches and hybrid core counts. Every file is optional: a virtual
    // machine has no cpufreq, and only hybrid Intel processors have cpu_core and cpu_atom.
    internal static void ReadSysfsSpecs(ref CpuSpecs specs, string sysCpu, string sysDevices)
    {
        List<string> processors = ProcessorDirectories(sysCpu).ToList();

        int sockets = processors
            .Select(static processor => ReadText(Path.Combine(processor, "topology", "physical_package_id")))
            .Where(static id => id != null)
            .Distinct()
            .Count();

        if (sockets > 0) {
            specs.CpuSockets = (uint)sockets;
        }

        // intel_pstate gives the base frequency, which Windows and the "Base speed" label mean.
        // Other drivers give only the range, and the top of it is the nearest.
        string? cpu0 = processors.FirstOrDefault(static path => Path.GetFileName(path) == "cpu0");

        double baseMhz = cpu0 != null && ReadKilohertz(Path.Combine(cpu0, "cpufreq", "base_frequency")) is { } baseKhz
            ? baseKhz / KilohertzPerMegahertz
            : 0;

        specs.CpuFrequency = baseMhz > 0 ? baseMhz : MaxFrequencyMhz(processors);

        ReadCaches(ref specs, processors);
        ReadHybridCores(ref specs, sysCpu, sysDevices);
    }

    private static string? ReadText(string path)
    {
        try {
            return File.Exists(path) ? File.ReadAllText(path).Trim() : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            return null;
        }
    }

    // Since kernel 5.6 the kernel hides the vmx (Intel) or svm (AMD) flag when the firmware has
    // turned virtualisation off. ARM has no such flag, but /dev/kvm is there when KVM can run.
    internal static bool ReadVirtualizationEnabled(string cpuInfoPath, string kvmPath)
    {
        try {
            foreach (string line in File.ReadLines(cpuInfoPath)) {
                int colon = line.IndexOf(':');

                if (colon > 0 && line.AsSpan(0, colon).Trim().SequenceEqual("flags")) {
                    string[] flags = line[(colon + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);

                    if (flags.Contains("vmx") || flags.Contains("svm")) {
                        return true;
                    }

                    break;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            // Fall through to /dev/kvm.
        }

        return File.Exists(kvmPath);
    }
}
#endif
