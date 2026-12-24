using System.Globalization;
using Task.Monitor.Resources;
using Task.Monitor.System.Services.Thermal;

namespace Task.Monitor.Extensions;

public static class ThermalMetricsExtensions
{
    public static double? CpuTemperature(this ThermalMetrics metrics) =>
        PrimaryTemperature(metrics, ThermalComponent.Cpu, componentId: null);

    public static double? DiskTemperature(this ThermalMetrics metrics, int diskIndex) =>
        PrimaryTemperature(metrics, ThermalComponent.Disk, diskIndex.ToString());

    public static double? GpuTemperature(this ThermalMetrics metrics, long adapterLuid) =>
        PrimaryTemperature(metrics, ThermalComponent.Gpu, adapterLuid.ToString());

    private static bool IsPreferred(ThermalSensor candidate, ThermalSensor current)
    {
        int candidateSource = SourceRank(candidate.Source);
        int currentSource   = SourceRank(current.Source);

        if (candidateSource != currentSource) {
            return candidateSource > currentSource;
        }

        int candidateName = NameRank(candidate.SensorName);
        int currentName   = NameRank(current.SensorName);

        if (candidateName != currentName) {
            return candidateName > currentName;
        }

        return candidate.Celsius > current.Celsius;
    }

    private static int NameRank(string sensorName) => sensorName switch {
        "Composite" or "GPU" or "Drive" or "Package" or "Edge" => 1,
                                                             _ => 0
    };

    public static double? PrimaryTemperature(
        this ThermalMetrics metrics, ThermalComponent component, string? componentId)
    {
        ThermalSensor? best = null;

        foreach (ThermalSensor sensor in metrics.Sensors) {
            if (sensor.Component != component) {
                continue;
            }

            if (componentId != null && sensor.ComponentId != componentId) {
                continue;
            }

            if (best is null || IsPreferred(sensor, best)) {
                best = sensor;
            }
        }

        return best?.Celsius;
    }

    private static int SourceRank(ThermalSource source) => source switch {
        ThermalSource.NvApi or ThermalSource.Adl              => 3,
        ThermalSource.NvmeHealthLog or ThermalSource.AtaSmart => 3,
        ThermalSource.Smc or ThermalSource.HidSensor          => 3,
        ThermalSource.Hwmon or ThermalSource.Nvml             => 3,
        ThermalSource.AcpiThermalZone                         => 1,
        ThermalSource.ThermalZone                             => 1,
                                                            _ => 0
    };

    public static string ToComponentText(this ThermalComponent component, string componentId) => component switch {
        ThermalComponent.Cpu     => string.IsNullOrEmpty(componentId) ? Strings.ThermalsCpu : string.Format(CultureInfo.CurrentCulture, Strings.ThermalsCpuNumbered, componentId),
        ThermalComponent.Gpu     => Strings.SnapshotGpu,
        ThermalComponent.Disk    => string.Format(CultureInfo.CurrentCulture, Strings.SnapshotDiskLabelShort, componentId),
        ThermalComponent.Battery => Strings.ThermalsBattery,
        ThermalComponent.Chipset => Strings.ThermalsChipset,
        ThermalComponent.Ambient => Strings.ThermalsAmbient,
                               _ => Strings.ThermalsSystem
    };

    public static string ToDisplayName(this ThermalSensor sensor, string? componentLabel) =>
        string.IsNullOrEmpty(componentLabel)
            ? sensor.SensorName
            : $"{componentLabel} — {sensor.SensorName}";

    public static string ToLoadText(this FanReading fan) =>
        fan.MaxRpm > 0 ? $"{Math.Clamp(fan.Rpm / fan.MaxRpm, 0, 1) * 100:0}%" : Strings.CommonNotAvailable;

    public static string ToRpmText(this double rpm) => $"{rpm:N0}";

    public static string ToSpeedText(this FanReading fan) =>
        fan.Rpm < 1 ? Strings.FanOff : fan.Rpm.ToRpmText();

    public static string ToTemperatureText(this double celsius) => $"{celsius:0}°C";

    public static string ToTemperatureText(this double? celsius) =>
        celsius is { } value ? value.ToTemperatureText() : Strings.CommonNotAvailable;
}
