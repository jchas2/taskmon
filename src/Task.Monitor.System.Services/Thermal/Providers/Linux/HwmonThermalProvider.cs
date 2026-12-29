#if __LINUX__
using Task.Monitor.System.Services.Common;
using Task.Monitor.System.Services.Disk;

namespace Task.Monitor.System.Services.Thermal.Providers.Linux;

// A sensor to read each cycle. A drive's is matched to its disk by device when read, as the
// disks can be listed after the chips; a GPU's is skipped while the GPU is runtime-suspended.
internal sealed record PlannedSensor(
    ThermalComponent Component,
    string           ComponentId,
    string           SensorName,
    string           InputPath,
    double?          WarningCelsius,
    double?          CriticalCelsius)
{
    public bool    CheckPlausible { get; init; }
    public string? DiskDevicePath { get; init; }
    public string? GpuDevicePath  { get; init; }
}

// Temperatures from the kernel's hwmon drivers, each chip classified by its driver: the CPU's
// (coretemp, k10temp), drives' (nvme, drivetemp), GPUs' (on their PCI device), batteries' and
// memory modules'. Any other chip's sensors count as the system's.
internal sealed class HwmonThermalProvider(
    IReadOnlyList<HwmonChip>        chips,
    Func<IReadOnlyList<DiskDevice>> getDisks,
    string                          sysBlock = HwmonThermalProvider.SysBlock)
    : IReadingProvider<ThermalSensor>
{
    public const string SysBlock = "/sys/block";

    // Motherboard chips read an input with nothing wired to it as 0, or 127 and up.
    private const double UnconnectedCelsius = 127;

    private readonly List<PlannedSensor> sensors = [];

    private byte[]                     buffer         = new byte[64];
    private Dictionary<string, string> diskIdByDevice = new(StringComparer.Ordinal);
    private IReadOnlyList<DiskDevice>? mappedDisks;

    private static string? BatteryName(HwmonChip chip) =>
        chip.DevicePath is { } device &&
        device.Contains("/power_supply/", StringComparison.Ordinal) &&
        SysFs.ReadText(Path.Combine(device, "type")) == "Battery"
            ? Path.GetFileName(device)
            : null;

    public string Diagnostic { get; private set; } = string.Empty;

    internal static string GpuSensorName(string? label) =>
        label switch {
            null or ""      => "GPU",
            "edge"          => "Edge",
            "junction"      => "Junction",
            "mem" or "vram" => "Memory",
            "pkg"           => "Package",
                          _ => char.ToUpperInvariant(label[0]) + label[1..]
        };

    // A peripheral's power supply (a mouse's battery) has scope Device.
    private static bool IsPeripheral(HwmonChip chip) =>
        chip.DevicePath is { } device && SysFs.ReadText(Path.Combine(device, "scope")) == "Device";

    internal static bool IsPlausible(double celsius) => celsius is > 0 and < UnconnectedCelsius;

    private void MapDisks()
    {
        IReadOnlyList<DiskDevice> disks = getDisks();

        if (ReferenceEquals(disks, mappedDisks)) {
            return;
        }

        Dictionary<string, string> map = new(StringComparer.Ordinal);

        foreach (DiskDevice disk in disks) {
            if (disk.KernelName.Length > 0 && SysFs.ResolveLink(Path.Combine(sysBlock, disk.KernelName, "device")) is { } device) {
                map[device] = disk.Index.ToString();
            }
        }

        mappedDisks    = disks;
        diskIdByDevice = map;
    }

    public string Name => "hwmon";

    // "Package id 1", or "Physical id 1" on older kernels, names the package the chip's cores are on.
    internal static string? PackageNumber(string? label) =>
        label is { } text &&
        (text.StartsWith("Package id ", StringComparison.Ordinal) || text.StartsWith("Physical id ", StringComparison.Ordinal))
            ? text[(text.LastIndexOf(' ') + 1)..]
            : null;

    internal static List<PlannedSensor> Plan(IReadOnlyList<HwmonChip> chips)
    {
        List<PlannedSensor> planned = [];
        HashSet<string>     keys    = new(StringComparer.Ordinal);

        bool            severalPackages = chips.Count(chip => chip.Name == "coretemp") > 1;
        List<HwmonChip> amdCpus         = [.. chips.Where(chip => chip.Name is "k10temp" or "zenpower")];
        List<HwmonChip> memoryModules   = [.. chips.Where(chip => chip.Name is "jc42" or "spd5118")];

        foreach (HwmonChip chip in chips) {
            // A thermal zone's chip repeats the zone, and the SMC has its own provider.
            if (chip.IsThermalZone || chip.Name == SmcHwmonThermalProvider.ChipName) {
                continue;
            }

            IEnumerable<PlannedSensor> chipSensors = chip.Name switch {
                "coretemp"                              => PlanCoretemp(chip, severalPackages),
                "k10temp" or "zenpower"                 => PlanAmdCpu(chip, amdCpus.Count > 1 ? amdCpus.IndexOf(chip).ToString() : string.Empty),
                "nvme"                                  => PlanDrive(chip, "Composite"),
                "drivetemp"                             => PlanDrive(chip, "Drive"),
                "jc42" or "spd5118"                     => PlanMemory(chip, memoryModules.IndexOf(chip) + 1),
                _ when Hwmon.IsGpuDriver(chip.Name)     => PlanGpu(chip),
                _ when IsPeripheral(chip)               => [],
                _ when BatteryName(chip) is { } battery => chip.Temperatures.Select(temperature => Sensor(
                    ThermalComponent.Battery,
                    string.Empty,
                    battery,
                    temperature)),
                                                      _ => PlanOther(chip)
            };

            foreach (PlannedSensor sensor in chipSensors) {
                // Two chips of one kind would give the same names, so the second says which chip it
                // is. A drive's ID is its disk's, found when read, so it's told apart by device.
                PlannedSensor unique = keys.Add($"{sensor.Component}:{sensor.DiskDevicePath ?? sensor.ComponentId}:{sensor.SensorName}")
                    ? sensor
                    : sensor with { SensorName = $"{sensor.SensorName} ({Path.GetFileName(chip.Path)})" };

                planned.Add(unique);
            }
        }

        return planned;
    }

    // k10temp's Tctl is the temperature fan control works from, offset above the die's on some
    // parts; Tdie, where given, is the die's own.
    private static IEnumerable<PlannedSensor> PlanAmdCpu(HwmonChip chip, string componentId)
    {
        bool hasTdie = chip.Temperatures.Any(temperature => temperature.Label == "Tdie");

        return chip.Temperatures.Select(temperature => Sensor(
            ThermalComponent.Cpu,
            componentId,
            temperature.Label switch {
                "Tdie"                                               => "Package",
                "Tctl"                                               => hasTdie ? "Tctl" : "Package",
                ['T', 'c', 'c', 'd', .. var ccd] when ccd.Length > 0 => $"CCD {ccd}",
                null                                                 => $"temp{temperature.Number}",
                                                           { } label => label
            },
            temperature));
    }

    private static IEnumerable<PlannedSensor> PlanCoretemp(HwmonChip chip, bool severalPackages)
    {
        string? package     = chip.Temperatures.Select(temperature => PackageNumber(temperature.Label)).FirstOrDefault(number => number != null);
        string  componentId = severalPackages ? package ?? string.Empty : string.Empty;

        return chip.Temperatures.Select(temperature => Sensor(
            ThermalComponent.Cpu,
            componentId,
            PackageNumber(temperature.Label) != null ? "Package" : temperature.Label ?? $"temp{temperature.Number}",
            temperature));
    }

    private static IEnumerable<PlannedSensor> PlanDrive(HwmonChip chip, string unlabelled) =>
        chip.DevicePath is { } device
            ? chip.Temperatures.Select(temperature => Sensor(
                ThermalComponent.Disk,
                string.Empty,
                temperature.Label ?? unlabelled,
                temperature) with { DiskDevicePath = device })
            : [];

    private static IEnumerable<PlannedSensor> PlanGpu(HwmonChip chip) =>
        chip.DevicePath is { } device && PciAddress.FindInPath(device) is { } address
            ? chip.Temperatures.Select(temperature => Sensor(
                ThermalComponent.Gpu,
                address.ToLuid().ToString(),
                GpuSensorName(temperature.Label),
                temperature) with { GpuDevicePath = device })
            : [];

    private static IEnumerable<PlannedSensor> PlanMemory(HwmonChip chip, int module) =>
        chip.Temperatures.Select(temperature => Sensor(
            ThermalComponent.Memory,
            string.Empty,
            $"DIMM {module}",
            temperature));

    private static IEnumerable<PlannedSensor> PlanOther(HwmonChip chip) =>
        chip.Temperatures.Select(temperature => Sensor(
            ThermalComponent.Other,
            string.Empty,
            $"{chip.Name} {temperature.Label ?? $"temp{temperature.Number}"}",
            temperature) with { CheckPlausible = true });

    public IEnumerable<ThermalSensor> Read()
    {
        MapDisks();

        string? checkedGpu = null;
        bool    suspended  = false;

        foreach (PlannedSensor sensor in sensors) {
            string? componentId = sensor.DiskDevicePath is { } disk ? diskIdByDevice.GetValueOrDefault(disk) : sensor.ComponentId;

            if (componentId == null) {
                continue;
            }

            if (sensor.GpuDevicePath is { } gpu) {
                if (gpu != checkedGpu) {
                    checkedGpu = gpu;
                    suspended  = Hwmon.IsSuspended(gpu, ref buffer);
                }

                if (suspended) {
                    continue;
                }
            }

            if (Hwmon.ReadCelsius(sensor.InputPath, ref buffer) is not { } celsius || (sensor.CheckPlausible && !IsPlausible(celsius))) {
                continue;
            }

            yield return new ThermalSensor {
                Component       = sensor.Component,
                ComponentId     = componentId,
                SensorName      = sensor.SensorName,
                Celsius         = celsius,
                WarningCelsius  = sensor.WarningCelsius,
                CriticalCelsius = sensor.CriticalCelsius,
                Source          = ThermalSource.Hwmon
            };
        }
    }

    // The chip's high limit is a warning only when it sits below the critical one; coretemp gives
    // the same value for both.
    private static PlannedSensor Sensor(
        ThermalComponent component,
        string           componentId,
        string           sensorName,
        HwmonTemperature temperature) =>
        new(
            component,
            componentId,
            sensorName,
            temperature.InputPath,
            temperature.MaxCelsius is { } max && (temperature.CriticalCelsius is not { } critical || max < critical) ? max : null,
            temperature.CriticalCelsius);

    public bool TryInitialise()
    {
        sensors.AddRange(Plan(chips));

        if (sensors.Count == 0) {
            Diagnostic = $"NOT FOUND, {Hwmon.SysClassHwmon} has no temperatures this build reads";
            return false;
        }

        return true;
    }
}
#endif
