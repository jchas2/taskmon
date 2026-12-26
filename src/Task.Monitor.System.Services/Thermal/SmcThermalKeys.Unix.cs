#if __UNIX__
namespace Task.Monitor.System.Services.Thermal;

// The key meanings are undocumented; Apple Silicon is grouped by prefix, Intel by the long-standing key names.
// macOS reads the keys from the SMC itself; Linux finds them at the end of macsmc_hwmon's labels.
internal static class SmcThermalKeys
{
    public const string EfficiencyCores  = "E-Cores";
    public const string HottestSensor    = "Hottest";
    public const string PerformanceCores = "P-Cores";

    private const double MaximumCelsius = 130;
    private const double MinimumCelsius = 5;

    public readonly record struct Group(ThermalComponent Component, string Cluster);

    private static readonly Group ambient = new(ThermalComponent.Ambient, string.Empty);
    private static readonly Group battery = new(ThermalComponent.Battery, string.Empty);
    private static readonly Group cpu     = new(ThermalComponent.Cpu,     string.Empty);
    private static readonly Group gpu     = new(ThermalComponent.Gpu,     string.Empty);

    public static Group? Classify(string key, bool appleSilicon)
    {
        if (key is ['T', 'B', >= '0' and <= '9', 'T']) {
            return battery;
        }

        return appleSilicon ? ClassifyAppleSilicon(key) : ClassifyIntel(key);
    }

    private static Group? ClassifyAppleSilicon(string key) => key switch {
        ['T', 'p', _, _] => new Group(ThermalComponent.Cpu, PerformanceCores),
        ['T', 'e', _, _] => new Group(ThermalComponent.Cpu, EfficiencyCores),
        ['T', 'g', _, _] => gpu,
        ['T', 'a', _, _] => ambient,
                       _ => null
    };

    private static Group? ClassifyIntel(string key) => key switch {
        "TCXC"                                                         => cpu,
        ['T', 'C', >= '0' and <= '9', 'C' or 'D' or 'E' or 'F' or 'P'] => cpu,
        ['T', 'G', '0', 'D' or 'H' or 'P']                             => gpu,
        ['T', 'A', >= '0' and <= '9', 'P']                             => ambient,
                                                                     _ => null
    };

    public static IEnumerable<(Group Group, double Celsius)> Hottest(IEnumerable<(Group Group, double Celsius)> readings) =>
        readings
            .Where(reading => reading.Celsius is >= MinimumCelsius and <= MaximumCelsius)
            .GroupBy(reading => reading.Group)
            .Select(group => (group.Key, group.Max(reading => reading.Celsius)));
}
#endif
