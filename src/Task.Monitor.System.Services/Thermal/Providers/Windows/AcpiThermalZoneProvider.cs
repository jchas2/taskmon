#if __WIN32__
using Task.Monitor.System.Native;
using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.Thermal.Providers.Windows;

internal sealed class AcpiThermalZoneProvider : IReadingProvider<ThermalSensor>
{
    private const string Namespace = @"root\WMI";
    private const string Wql       = "SELECT InstanceName, CurrentTemperature, CriticalTripPoint FROM MSAcpi_ThermalZoneTemperature";

    // WMI calls are expensive, so a result is reused for a couple of seconds.
    private static readonly TimeSpan CacheWindow = TimeSpan.FromMilliseconds(2500);

    private List<ThermalSensor> cached = new();

    private bool     available;
    private DateTime lastQueryUtc;

    public string Diagnostic { get; private set; } = string.Empty;

    public string Name => "ACPI Thermal Zones";

    public IEnumerable<ThermalSensor> Read()
    {
        if (!available) {
            return [];
        }

        if (DateTime.UtcNow - lastQueryUtc < CacheWindow) {
            return cached;
        }

        List<ThermalSensor> sensors = new();

        foreach (Dictionary<string, object?> row in 
            WmiClient.Query(
                Namespace, 
                Wql, 
                "InstanceName", 
                "CurrentTemperature", 
                "CriticalTripPoint")) {

            string? instanceName = row.GetValueOrDefault("InstanceName") as string;

            if (AcpiThermalZone.TenthKelvinToCelsius(
                    ToDouble(row.GetValueOrDefault("CurrentTemperature"))) is not { } celsius) {
                continue;
            }

            sensors.Add(new ThermalSensor {
                Component       = AcpiThermalZone.ClassifyZone(instanceName),
                ComponentId     = string.Empty,
                SensorName      = $"ACPI {AcpiThermalZone.ZoneLabel(instanceName)}",
                Celsius         = celsius,
                CriticalCelsius = AcpiThermalZone.TenthKelvinToCelsius(
                    ToDouble(row.GetValueOrDefault("CriticalTripPoint"))),
                Source          = ThermalSource.AcpiThermalZone
            });
        }

        cached       = sensors;
        lastQueryUtc = DateTime.UtcNow;
        return sensors;
    }

    private static double ToDouble(object? value) => value switch {
        double d                                                => d,
        float  f                                                => f,
        int    i                                                => i,
        uint   u                                                => u,
        long   l                                                => l,
        ulong  ul                                               => ul,
        short  s                                                => s,
        ushort us                                               => us,
        string str when double.TryParse(str, out double parsed) => parsed,
                                                              _ => 0
    };

    public bool TryInitialise()
    {
        // Many machines have no ACPI thermal zones, and reading them may need elevation.
        try {
            int zones = WmiClient.Query(
                Namespace,
                Wql,
                out ComFailure? failure,
                "InstanceName").Count;

            available  = zones > 0;
            Diagnostic = failure is { } failed ? $"FAILED, {failed}"
                : available                    ? $"OK, {zones} zones"
                :                                "NOT FOUND, no ACPI thermal zones";
        }
        catch (Exception ex) {
            available  = false;
            Diagnostic = $"FAILED with {ex.GetType().Name}: {ex.Message}";
        }

        return available;
    }
}
#endif
