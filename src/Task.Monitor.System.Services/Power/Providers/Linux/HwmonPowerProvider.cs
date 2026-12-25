#if __LINUX__
using System.Diagnostics;
using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.Power.Providers.Linux;

internal sealed record PlannedPowerInput(
    PowerComponent Component,
    string         ComponentId,
    string         Rail,
    HwmonPower     Input,
    PowerSource    Source)
{
    public string? GpuDevicePath { get; init; }
}

internal sealed class HwmonPowerProvider(IReadOnlyList<HwmonChip> chips, EnergyMeter meter) : IReadingProvider<PowerReading>
{
    public const string PowerMeterChip = "acpi_power_meter";

    private const double MaximumWatts  = 2000;
    private const double MicrosPerUnit = 1_000_000.0;

    private readonly List<PlannedPowerInput> inputs = [];

    private byte[] buffer = new byte[32];

    public string Diagnostic { get; private set; } = string.Empty;

    public string Name => "hwmon";

    internal static List<PlannedPowerInput> Plan(IReadOnlyList<HwmonChip> chips)
    {
        List<PlannedPowerInput> planned = [];

        foreach (HwmonChip chip in chips) {
            if (chip.Power.Count == 0) {
                continue;
            }

            if (chip.Name == PowerMeterChip && chip.Power.FirstOrDefault(input => !input.IsEnergy) is { } meter) {
                planned.Add(new PlannedPowerInput(
                    PowerComponent.System,
                    string.Empty,
                    PowerRails.System,
                    meter,
                    PowerSource.PowerMeter));
            }
            else if (Hwmon.IsGpuDriver(chip.Name) && chip.DevicePath is { } device && PciAddress.FindInPath(device) is { } address) {
                planned.Add(new PlannedPowerInput(
                    PowerComponent.Gpu,
                    address.ToLuid().ToString(),
                    PowerRails.Gpu,
                    chip.Power[0],
                    PowerSource.Hwmon) { GpuDevicePath = device });
            }
        }

        return planned;
    }

    public IEnumerable<PowerReading> Read()
    {
        long timestamp = Stopwatch.GetTimestamp();

        foreach (PlannedPowerInput planned in inputs) {
            string path = planned.Input.InputPath;

            if (planned.GpuDevicePath is { } gpu && Hwmon.IsSuspended(gpu, ref buffer)) {
                meter.Forget(path);
                continue;
            }

            if (ProcFs.ReadNumber(path, ref buffer) is not { } value) {
                continue;
            }

            double? watts = planned.Input.IsEnergy
                ? meter.Watts(
                    path,
                    value,
                    maxRange: 0,
                    timestamp)
                : value / MicrosPerUnit;

            if (watts is >= 0 and < MaximumWatts) {
                yield return new PowerReading {
                    Component   = planned.Component,
                    ComponentId = planned.ComponentId,
                    Rail        = planned.Rail,
                    Watts       = watts.Value,
                    Source      = planned.Source
                };
            }
        }
    }

    public bool TryInitialise()
    {
        inputs.AddRange(Plan(chips));

        if (inputs.Count == 0) {
            Diagnostic = $"NOT FOUND, no GPU or power meter chip in {Hwmon.SysClassHwmon} reports power";
            return false;
        }

        // An energy counter's first read seeds the meter, so the next cycle has a rate.
        long timestamp = Stopwatch.GetTimestamp();

        foreach (PlannedPowerInput planned in inputs.Where(planned => planned.Input.IsEnergy)) {
            if (planned.GpuDevicePath is { } gpu && Hwmon.IsSuspended(gpu, ref buffer)) {
                continue;
            }

            if (ProcFs.ReadNumber(planned.Input.InputPath, ref buffer) is { } microjoules) {
                meter.Seed(planned.Input.InputPath, microjoules, timestamp);
            }
        }

        return true;
    }
}
#endif
