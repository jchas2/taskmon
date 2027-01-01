#if __LINUX__
using System.Globalization;

namespace Task.Monitor.System.Services.Common;

internal sealed record HwmonTemperature(
    int     Number,
    string? Label,
    string  InputPath,
    double? MaxCelsius,
    double? CriticalCelsius);

internal sealed record HwmonFan(
    int     Number,
    string? Label,
    string  InputPath,
    double  MinRpm,
    double  MaxRpm);

internal sealed record HwmonPower(
    int     Number,
    string? Label,
    string  InputPath,
    bool    IsEnergy);

// A hardware monitoring chip in /sys/class/hwmon.
internal sealed class HwmonChip
{
    public required string        Name         { get; init; }
    public required string        Path         { get; init; }
    public string?                DevicePath   { get; init; }
    public List<HwmonFan>         Fans         { get; } = [];
    public List<HwmonPower>       Power        { get; } = [];
    public List<HwmonTemperature> Temperatures { get; } = [];

    // A thermal zone registers a chip named after itself, for the zone's own sensor.
    public bool IsThermalZone => DevicePath?.StartsWith(Hwmon.VirtualThermal, StringComparison.Ordinal) == true;
}

internal static class Hwmon
{
    public const string SysClassHwmon  = "/sys/class/hwmon";
    public const string VirtualThermal = "/sys/devices/virtual/thermal/";

    private const double MaximumCelsius      = 150;
    private const double MaximumLimitCelsius = 150;
    private const double MillisPerUnit       = 1000.0;
    private const double MinimumCelsius      = -40;

    private static readonly HashSet<string> gpuDrivers = new(StringComparer.Ordinal) {
        "amdgpu", 
        "i915", 
        "nouveau", 
        "radeon", 
        "xe"
    };

    public static bool IsGpuDriver(string name) => gpuDrivers.Contains(name);

    public static bool IsSuspended(string devicePath, ref byte[] buffer)
    {
        int length = ProcFs.Read(Path.Combine(devicePath, "power", "runtime_status"), ref buffer, out _);
        return length > 0 && buffer.AsSpan(0, length).StartsWith("suspended"u8);
    }

    public static List<HwmonChip> ListChips(string root = SysClassHwmon)
    {
        List<HwmonChip>            chips        = [];
        List<(int Number, string Path)> entries = [];

        foreach (string entry in SysFs.ListEntries(root)) {
            if (TryParseNumber(Path.GetFileName(entry), "hwmon", out int number)) {
                entries.Add((number, entry));
            }
        }

        entries.Sort();

        foreach ((_, string path) in entries) {
            // Old drivers keep their files in the device's folder rather than the chip's.
            string folder = File.Exists(Path.Combine(path, "name")) ? path : Path.Combine(path, "device");

            if (SysFs.ReadText(Path.Combine(folder, "name")) is not { } name) {
                continue;
            }

            HwmonChip chip = new() {
                Name       = name,
                Path       = path,
                DevicePath = SysFs.ResolveLink(Path.Combine(path, "device"))
            };

            foreach (string file in SysFs.ListEntries(folder).Select(Path.GetFileName).OfType<string>().Order(StringComparer.Ordinal)) {
                if (TryParseInput(file, "temp", out int number)) {
                    chip.Temperatures.Add(new HwmonTemperature(
                        number,
                        SysFs.ReadText(Path.Combine(folder, $"temp{number}_label")),
                        Path.Combine(folder, file),
                        ToLimitCelsius(SysFs.ReadLong(Path.Combine(folder, $"temp{number}_max"))),
                        ToLimitCelsius(SysFs.ReadLong(Path.Combine(folder, $"temp{number}_crit")))));
                }
                else if (TryParseInput(file, "fan", out number)) {
                    chip.Fans.Add(new HwmonFan(
                        number,
                        SysFs.ReadText(Path.Combine(folder, $"fan{number}_label")),
                        Path.Combine(folder, file),
                        Math.Max(0, SysFs.ReadLong(Path.Combine(folder, $"fan{number}_min")) ?? 0),
                        Math.Max(0, SysFs.ReadLong(Path.Combine(folder, $"fan{number}_max")) ?? 0)));
                }
                else if (TryParseFile(
                    file,
                    "power",
                    "_average",
                    out number) ||
                         (TryParseInput(file, "power", out number) && !File.Exists(Path.Combine(folder, $"power{number}_average")))) {

                    chip.Power.Add(new HwmonPower(
                        number,
                        SysFs.ReadText(Path.Combine(folder, $"power{number}_label")),
                        Path.Combine(folder, file),
                        IsEnergy: false));
                }
                else if (TryParseInput(file, "energy", out number)) {
                    chip.Power.Add(new HwmonPower(
                        number,
                        SysFs.ReadText(Path.Combine(folder, $"energy{number}_label")),
                        Path.Combine(folder, file),
                        IsEnergy: true));
                }
            }

            chip.Temperatures.Sort((left, right) => left.Number.CompareTo(right.Number));
            chip.Fans.Sort((left, right) => left.Number.CompareTo(right.Number));
            chip.Power.Sort((left, right) => (left.IsEnergy, left.Number).CompareTo((right.IsEnergy, right.Number)));
            chips.Add(chip);
        }

        return chips;
    }

    public static double? ReadCelsius(string path, ref byte[] buffer) =>
        ProcFs.ReadNumber(path, ref buffer) / MillisPerUnit is { } celsius and > MinimumCelsius and < MaximumCelsius
            ? celsius
            : null;

    internal static double? ToLimitCelsius(long? millidegrees) =>
        millidegrees is { } value && value > 0 && value / MillisPerUnit <= MaximumLimitCelsius ? value / MillisPerUnit : null;

    internal static bool TryParseFile(
        string  file,
        string  kind,
        string  suffix,
        out int number)
    {
        number = 0;

        // "power2_average" is file "_average" of input 2 of kind "power".
        return file.EndsWith(suffix, StringComparison.Ordinal) &&
            TryParseNumber(file[..^suffix.Length], kind, out number);
    }

    // "temp12_input" is input 12 of kind "temp".
    internal static bool TryParseInput(string file, string kind, out int number) =>
        TryParseFile(
            file,
            kind,
            "_input",
            out number);

    internal static bool TryParseNumber(string name, string prefix, out int number)
    {
        number = 0;

        return name.StartsWith(prefix, StringComparison.Ordinal) &&
            int.TryParse(
                name.AsSpan(prefix.Length),
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out number);
    }
}
#endif
