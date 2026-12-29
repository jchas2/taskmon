#if __LINUX__
using System.Globalization;
using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.Cpu;

public partial class CpuService
{
    private const string KvmPath               = "/dev/kvm";
    private const string CpuInfoPath           = "/proc/cpuinfo";
    private const double KilohertzPerMegahertz = 1000.0;
    private const string SysCpu                = "/sys/devices/system/cpu";
    private const string SysDevices            = "/sys/devices";

    private static readonly string[] lscpuPaths = ["/usr/bin/lscpu", "/bin/lscpu"];

    private static string GetCpuNameInternal() =>
        ReadCpuName(CpuInfoPath) is { Length: > 0 } name ? name : ReadLscpuName();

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

    internal static ulong ParseCacheSize(string size)
    {
        ulong scale = size.EndsWith('K') ? 1024UL
            : size.EndsWith('M') ? 1024UL * 1024
            : size.EndsWith('G') ? 1024UL * 1024 * 1024
            : 1;

        string digits = scale == 1 
            ? size 
            : size[..^1];

        return ulong.TryParse(
            digits,
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out ulong value) ? value * scale : 0;
    }

    internal static List<int> ParseCpuList(string list)
    {
        List<int> cpus = [];

        // The CPU numbers in a kernel cpu list such as "0-3,8,10-11".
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

    internal static string ParseLscpuName(string output)
    {
        string       vendor = string.Empty;
        List<string> models = [];

        foreach (string line in output.Split('\n')) {
            int colon = line.IndexOf(':');

            if (colon < 0) {
                continue;
            }

            string value = line[(colon + 1)..].Trim();

            switch (line[..colon].Trim()) {
                case "Vendor ID":
                    vendor = value;
                    break;
                case "Model name" when value != "-":
                    models.Add(value);
                    break;
            }
        }

        return $"{vendor} {string.Join(" + ", models.Distinct())}".Trim();
    }

    private static IEnumerable<string> ProcessorDirectories(string sysCpu)
    {
        if (!Directory.Exists(sysCpu)) {
            return [];
        }
        
        // The processor directories, cpu0 to cpuN, of /sys/devices/system/cpu.
        return Directory.EnumerateDirectories(sysCpu, "cpu*")
            .Where(static path => Path.GetFileName(path).AsSpan(3) is { Length: > 0 } number &&
                                  !number.ContainsAnyExceptInRange('0', '9'));
    }

    private static void ReadCaches(ref CpuSpecs specs, IEnumerable<string> processors)
    {
        HashSet<string> seen = new(StringComparer.Ordinal);

        foreach (string processor in processors) {
            string cacheDirectory = Path.Combine(processor, "cache");

            if (!Directory.Exists(cacheDirectory)) {
                continue;
            }

            foreach (string index in Directory.EnumerateDirectories(cacheDirectory, "index*")) {
                string? level  = SysFs.ReadText(Path.Combine(index, "level"));
                string? type   = SysFs.ReadText(Path.Combine(index, "type"));
                string? size   = SysFs.ReadText(Path.Combine(index, "size"));
                string? shared = SysFs.ReadText(Path.Combine(index, "shared_cpu_list"));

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

    private static void ReadHybridCores(ref CpuSpecs specs, string sysCpu, string sysDevices)
    {
        // Hybrid Intel processors list their performance and efficiency cores as two PMUs.
        string? performance = SysFs.ReadText(Path.Combine(sysDevices, "cpu_core", "cpus"));
        string? efficiency  = SysFs.ReadText(Path.Combine(sysDevices, "cpu_atom", "cpus"));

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
        SysFs.ReadText(path) is { } text && double.TryParse(
            text,
            NumberStyles.None,
            CultureInfo.InvariantCulture,
            out double khz) && khz > 0
            ? khz
            : null;

    // lscpu translates its labels, so it's run in the C locale.
    private static string ReadLscpuName() =>
        ExternalCommand.Find(lscpuPaths) is { } lscpu && ExternalCommand.Run("/usr/bin/env", ["LC_ALL=C", lscpu]) is { } output
            ? ParseLscpuName(output)
            : string.Empty;

    internal static void ReadSysfsSpecs(ref CpuSpecs specs, string sysCpu, string sysDevices)
    {
        List<string> processors = ProcessorDirectories(sysCpu).ToList();

        int sockets = processors
            .Select(static processor => SysFs.ReadText(Path.Combine(processor, "topology", "physical_package_id")))
            .Where(static id => id != null)
            .Distinct()
            .Count();

        if (sockets > 0) {
            specs.CpuSockets = (uint)sockets;
        }

        string? cpu0 = processors.FirstOrDefault(static path => Path.GetFileName(path) == "cpu0");

        double baseMhz = cpu0 != null && ReadKilohertz(Path.Combine(cpu0, "cpufreq", "base_frequency")) is { } baseKhz
            ? baseKhz / KilohertzPerMegahertz
            : 0;

        specs.CpuFrequency = baseMhz > 0 ? baseMhz : MaxFrequencyMhz(processors);

        ReadCaches(ref specs, processors);
        ReadHybridCores(ref specs, sysCpu, sysDevices);
    }

    internal static bool ReadVirtualizationEnabled(string cpuInfoPath, string kvmPath)
    {
        // Since kernel 5.6 the kernel hides the vmx (Intel) or svm (AMD) flag when the firmware has
        // turned virtualisation off. ARM has no such flag, but /dev/kvm is there when KVM can run.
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
