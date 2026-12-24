#if __LINUX__
using System.Buffers.Text;
using System.Globalization;

namespace Task.Monitor.System.Services.Common;

// A temperature input of a hwmon chip, with its limits in °C.
internal sealed record HwmonTemperature(
    int     Number,
    string? Label,
    string  InputPath,
    double? MaxCelsius,
    double? CriticalCelsius);

// A fan input, with the range the driver gives in RPM, or 0 for a bound it doesn't give.
internal sealed record HwmonFan(
    int     Number,
    string? Label,
    string  InputPath,
    double  MinRpm,
    double  MaxRpm);

// A hardware monitoring chip in /sys/class/hwmon: its driver's name, the device it watches, and
// its temperature and fan inputs. Labels and limits are read when the chips are listed, the
// inputs each cycle.
internal sealed class HwmonChip
{
    public required string        Name         { get; init; }
    public required string        Path         { get; init; }
    public string?                DevicePath   { get; init; }
    public List<HwmonFan>         Fans         { get; } = [];
    public List<HwmonTemperature> Temperatures { get; } = [];

    // A thermal zone registers a chip named after itself, for the zone's own sensor.
    public bool IsThermalZone => DevicePath?.StartsWith(Hwmon.VirtualThermal, StringComparison.Ordinal) == true;
}

internal static class Hwmon
{
    public const string SysClassHwmon  = "/sys/class/hwmon";
    public const string VirtualThermal = "/sys/devices/virtual/thermal/";

    private const double MaximumLimitCelsius = 150;
    private const double MillisPerUnit       = 1000.0;

    // Drivers whose chip is a GPU's, found on the GPU's own PCI device.
    private static readonly HashSet<string> GpuDrivers = new(StringComparer.Ordinal) { "amdgpu", "i915", "nouveau", "radeon", "xe" };

    public static bool IsGpuDriver(string name) => GpuDrivers.Contains(name);

    // Reading a runtime-suspended GPU's sensors wakes it on some kernels, so callers leave it be.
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
            }

            chip.Temperatures.Sort((left, right) => left.Number.CompareTo(right.Number));
            chip.Fans.Sort((left, right) => left.Number.CompareTo(right.Number));
            chips.Add(chip);
        }

        return chips;
    }

    // A millidegree input as °C, read each cycle, so without exceptions. Null when the driver
    // can't read the sensor just now.
    public static double? ReadCelsius(string path, ref byte[] buffer) =>
        ReadNumber(path, ref buffer) is { } millidegrees ? millidegrees / MillisPerUnit : null;

    public static long? ReadNumber(string path, ref byte[] buffer)
    {
        int length = ProcFs.Read(path, ref buffer, out _);

        return length > 0 && Utf8Parser.TryParse(buffer.AsSpan(0, length), out long value, out _) ? value : null;
    }

    // Drivers give 0, or a register's all-ones value, for a limit they don't know.
    internal static double? ToLimitCelsius(long? millidegrees) =>
        millidegrees is { } value && value > 0 && value / MillisPerUnit <= MaximumLimitCelsius ? value / MillisPerUnit : null;

    // "temp12_input" is input 12 of kind "temp".
    internal static bool TryParseInput(string file, string kind, out int number)
    {
        number = 0;

        return file.EndsWith("_input", StringComparison.Ordinal) &&
            TryParseNumber(file[..^"_input".Length], kind, out number);
    }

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
