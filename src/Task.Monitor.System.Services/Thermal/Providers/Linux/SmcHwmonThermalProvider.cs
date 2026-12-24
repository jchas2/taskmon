#if __LINUX__
using System.Runtime.InteropServices;
using Task.Monitor.System.Services.Common;
using Task.Monitor.System.Services.Gpu;

namespace Task.Monitor.System.Services.Thermal.Providers.Linux;

// A Mac's SMC through the macsmc_hwmon driver, whose labels end with the SMC key, as in
// "CPU Proximity Temperature (TC0P)". As on macOS, each group of keys shows its hottest.
internal sealed class SmcHwmonThermalProvider(IReadOnlyList<HwmonChip> chips, Func<IReadOnlyList<GpuDevice>> getGpus)
    : IReadingProvider<ThermalSensor>
{
    public const string ChipName = "macsmc_hwmon";

    private readonly List<(SmcThermalKeys.Group Group, string InputPath)> inputs = [];

    private byte[] buffer = new byte[32];

    public string Diagnostic { get; private set; } = string.Empty;

    // An Intel Mac's SMC GPU keys (TG0D, TG0P) are the discrete GPU's.
    internal static string GpuId(IReadOnlyList<GpuDevice> gpus) =>
        (gpus.FirstOrDefault(gpu => gpu.AdapterType == GpuDeviceParser.DiscreteAdapterType) ?? gpus.FirstOrDefault())?.AdapterLuid.ToString() ??
        string.Empty;

    public string Name => "SMC";

    public IEnumerable<ThermalSensor> Read()
    {
        List<(SmcThermalKeys.Group Group, double Celsius)> readings = [];

        foreach ((SmcThermalKeys.Group group, string inputPath) in inputs) {
            if (Hwmon.ReadCelsius(inputPath, ref buffer) is { } celsius) {
                readings.Add((group, celsius));
            }
        }

        string gpuId = GpuId(getGpus());

        return SmcThermalKeys.Hottest(readings).Select(reading => new ThermalSensor {
            Component   = reading.Group.Component,
            ComponentId = reading.Group.Component == ThermalComponent.Gpu ? gpuId : reading.Group.Cluster,
            SensorName  = SmcThermalKeys.HottestSensor,
            Celsius     = reading.Celsius,
            Source      = ThermalSource.Smc
        });
    }

    internal static bool TryGetKey(string? label, out string key)
    {
        key = string.Empty;

        if (label is not { Length: >= 6 } text || text[^1] != ')' || text[^6] != '(') {
            return false;
        }

        key = text[^5..^1];
        return true;
    }

    public bool TryInitialise()
    {
        if (chips.FirstOrDefault(chip => chip.Name == ChipName) is not { } smc) {
            Diagnostic = $"NOT FOUND, no {ChipName} chip";
            return false;
        }

        bool appleSilicon = RuntimeInformation.OSArchitecture == Architecture.Arm64;

        foreach (HwmonTemperature temperature in smc.Temperatures) {
            if (TryGetKey(temperature.Label, out string key) && SmcThermalKeys.Classify(key, appleSilicon) is { } group) {
                inputs.Add((group, temperature.InputPath));
            }
        }

        if (inputs.Count == 0) {
            Diagnostic = $"NOT FOUND, {ChipName} has no temperature keys this build knows";
            return false;
        }

        Diagnostic = $"OK, {inputs.Count} of {smc.Temperatures.Count} keys";
        return true;
    }
}
#endif
