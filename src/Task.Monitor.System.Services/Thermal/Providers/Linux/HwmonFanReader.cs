#if __LINUX__
using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.Thermal.Providers.Linux;

// Fans from the hwmon chips. 
internal sealed class HwmonFanReader
{
    private readonly HashSet<string> spun = new(StringComparer.Ordinal);

    private byte[]                               buffer = new byte[32];
    private List<(HwmonChip Chip, HwmonFan Fan)> fans   = [];

    internal static string FanName(string chipName, HwmonFan fan, int fansOnChip) =>
        fan.Label ?? (fansOnChip == 1 ? $"{chipName} fan" : $"{chipName} fan {fan.Number}");

    internal static bool IsShown(HwmonFan fan, bool hasSpun) => hasSpun || fan.Label != null || fan.MaxRpm > 0;

    public List<FanReading> Read()
    {
        List<FanReading> readings = [];

        foreach ((HwmonChip chip, HwmonFan fan) in fans) {
            // GPU fans are skipped while the GPU is runtime-suspended.
            if (Hwmon.IsGpuDriver(chip.Name) && chip.DevicePath is { } gpu && Hwmon.IsSuspended(gpu, ref buffer)) {
                continue;
            }

            // A motherboard header with no fan on it reads 0 RPM, as does a fan
            // that has stopped, so a fan is listed once it has spun, or when the driver names it or gives its
            // top speed. 
            if (ProcFs.ReadNumber(fan.InputPath, ref buffer) is not { } rpm) {
                continue;
            }

            if (rpm > 0) {
                spun.Add(fan.InputPath);
            }

            if (IsShown(fan, spun.Contains(fan.InputPath))) {
                readings.Add(new FanReading {
                    Name   = FanName(chip.Name, fan, chip.Fans.Count),
                    Rpm    = rpm,
                    MinRpm = fan.MinRpm,
                    MaxRpm = fan.MaxRpm
                });
            }
        }

        return readings;
    }

    public void Reset()
    {
        fans = [];
        spun.Clear();
    }

    // The chips are listed again each time ThermalService probes its providers.
    public void SetChips(IReadOnlyList<HwmonChip> chips) =>
        fans = [.. chips.SelectMany(chip => chip.Fans.Select(fan => (chip, fan)))];
}
#endif
