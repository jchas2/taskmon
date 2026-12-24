#if __LINUX__
using Task.Monitor.System.Services.Common;
using Task.Monitor.System.Services.Gpu;

namespace Task.Monitor.System.Services.Thermal.Providers.Linux;

internal sealed record ThermalZone(
    ThermalComponent Component,
    string           SensorName,
    string           TempPath,
    double?          WarningCelsius,
    double?          CriticalCelsius);

// The kernel's thermal zones, for the sensors no hwmon chip reads: ACPI zones, Wi-Fi cards, the
// chipset, and the CPU and GPU zones of ARM boards.
internal sealed class ThermalZoneProvider(IReadOnlyList<HwmonChip> chips, Func<IReadOnlyList<GpuDevice>> getGpus)
    : IReadingProvider<ThermalSensor>
{
    public const string SysClassThermal = "/sys/class/thermal";

    // Intel's DPTF policy zone reads a fixed value, not a sensor.
    private const string DptfPolicyZone = "INT3400";

    private readonly List<ThermalZone> zones = [];

    private byte[] buffer = new byte[32];

    internal static ThermalComponent ClassifyZone(string type)
    {
        string lower = type.ToLowerInvariant();

        return lower switch {
            _ when lower.Contains("gpu")                              => ThermalComponent.Gpu,
            _ when lower.Contains("cpu") || lower.Contains("x86_pkg") => ThermalComponent.Cpu,
            _ when lower.Contains("core") || lower.StartsWith("soc")  => ThermalComponent.Cpu,
            "tcpu" or "b0d4"                                          => ThermalComponent.Cpu,
            _ when lower.StartsWith("bat") || lower.Contains("batt")  => ThermalComponent.Battery,
            _ when lower.StartsWith("pch")                            => ThermalComponent.Chipset,
            _ when lower.Contains("ddr") || lower.Contains("mem")     => ThermalComponent.Memory,
                                                                    _ => ThermalComponent.Other
        };
    }

    public string Diagnostic { get; private set; } = string.Empty;

    // A zone repeats a chip when the chip is named after it, or for the CPU package, coretemp.
    internal static bool DuplicatesChip(string type, IReadOnlySet<string> chipNames) =>
        (type == "x86_pkg_temp" && chipNames.Contains("coretemp")) || chipNames.Contains(type.Replace('-', '_'));

    internal static List<ThermalZone> ListZones(string root, IReadOnlyList<HwmonChip> chips)
    {
        HashSet<string> chipNames = chips.Where(chip => !chip.IsThermalZone).Select(chip => chip.Name).ToHashSet(StringComparer.Ordinal);

        List<(int Number, string Path, string Type)> found = [];

        foreach (string entry in SysFs.ListEntries(root)) {
            if (Hwmon.TryParseNumber(Path.GetFileName(entry), "thermal_zone", out int number) &&
                SysFs.ReadText(Path.Combine(entry, "type")) is { } type &&
                !type.StartsWith(DptfPolicyZone, StringComparison.Ordinal) &&
                !DuplicatesChip(type, chipNames)) {

                found.Add((number, entry, type));
            }
        }

        found.Sort();

        // Zones can share a type (two acpitz), and are then told apart by number.
        HashSet<string>   types  = new(StringComparer.Ordinal);
        HashSet<string>   shared = found.Where(zone => !types.Add(zone.Type)).Select(zone => zone.Type).ToHashSet(StringComparer.Ordinal);
        List<ThermalZone> zones  = [];

        foreach ((int number, string path, string type) in found) {
            (double? warning, double? critical) = ParseTrips(ReadTrips(path));

            zones.Add(new ThermalZone(
                ClassifyZone(type),
                shared.Contains(type) ? $"{type} {number}" : type,
                Path.Combine(path, "temp"),
                warning,
                critical));
        }

        return zones;
    }

    public string Name => "Thermal zones";

    // The critical trip point, and as the warning the hot one, else the lowest passive one, where
    // the kernel starts to slow the device. The kernel writes -274000 for a trip that's off.
    internal static (double? WarningCelsius, double? CriticalCelsius) ParseTrips(IEnumerable<(string Type, long Millidegrees)> trips)
    {
        double? critical = null;
        double? hot      = null;
        double? passive  = null;

        foreach ((string type, long millidegrees) in trips) {
            if (Hwmon.ToLimitCelsius(millidegrees) is not { } celsius) {
                continue;
            }

            switch (type) {
                case "critical":
                    critical ??= celsius;
                    break;
                case "hot":
                    hot ??= celsius;
                    break;
                case "passive":
                    passive = Math.Min(passive ?? celsius, celsius);
                    break;
            }
        }

        return (hot ?? passive, critical);
    }

    public IEnumerable<ThermalSensor> Read()
    {
        IReadOnlyList<GpuDevice> gpus  = getGpus();
        string                   gpuId = gpus.Count == 1 ? gpus[0].AdapterLuid.ToString() : string.Empty;

        foreach (ThermalZone zone in zones) {
            // A zone whose sensor is off (a Wi-Fi card that's down) fails to read.
            if (Hwmon.ReadCelsius(zone.TempPath, ref buffer) is not { } celsius) {
                continue;
            }

            yield return new ThermalSensor {
                Component       = zone.Component,
                ComponentId     = zone.Component == ThermalComponent.Gpu ? gpuId : string.Empty,
                SensorName      = zone.SensorName,
                Celsius         = celsius,
                WarningCelsius  = zone.WarningCelsius,
                CriticalCelsius = zone.CriticalCelsius,
                Source          = ThermalSource.ThermalZone
            };
        }
    }

    private static List<(string Type, long Millidegrees)> ReadTrips(string zonePath)
    {
        List<(string Type, long Millidegrees)> trips = [];

        for (int i = 0; SysFs.ReadText(Path.Combine(zonePath, $"trip_point_{i}_type")) is { } type; i++) {
            if (SysFs.ReadLong(Path.Combine(zonePath, $"trip_point_{i}_temp")) is { } millidegrees) {
                trips.Add((type, millidegrees));
            }
        }

        return trips;
    }

    public bool TryInitialise()
    {
        zones.AddRange(ListZones(SysClassThermal, chips));

        if (zones.Count == 0) {
            Diagnostic = $"NOT FOUND, {SysClassThermal} has no zones that no hwmon chip already reads";
            return false;
        }

        return true;
    }
}
#endif
