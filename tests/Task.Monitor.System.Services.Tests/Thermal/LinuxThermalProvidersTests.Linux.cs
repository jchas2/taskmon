#if __LINUX__
using System.Runtime.InteropServices;
using Task.Monitor.System.Services.Common;
using Task.Monitor.System.Services.Cpu;
using Task.Monitor.System.Services.Disk;
using Task.Monitor.System.Services.Gpu;
using Task.Monitor.System.Services.Thermal;
using Task.Monitor.System.Services.Thermal.Providers.Linux;
using Xunit.Abstractions;

namespace Task.Monitor.System.Services.Tests.Thermal;

public sealed class LinuxThermalProvidersTests(ITestOutputHelper output) : IDisposable
{
    private const int MinimumDelay = 500;

    // 0000:03:00.0 as GpuService gives it: bus 3 << 8.
    private const string GpuDevice = "/sys/devices/pci0000:00/0000:00:01.1/0000:03:00.0";
    private const long   GpuLuid   = 0x300;

    private readonly string root = Directory.CreateTempSubdirectory("taskmon-hwmon-").FullName;

    [Fact]
    public void Amd_Cpus_Report_The_Die_As_The_Package()
    {
        List<PlannedSensor> tctlOnly = HwmonThermalProvider.Plan([
            Chip(
                "k10temp",
                "hwmon2",
                "/sys/devices/pci0000:00/0000:00:18.3",
                Temperature(1, "Tctl"),
                Temperature(3, "Tccd1"))
        ]);

        List<PlannedSensor> withTdie = HwmonThermalProvider.Plan([
            Chip(
                "k10temp",
                "hwmon2",
                "/sys/devices/pci0000:00/0000:00:18.3",
                Temperature(1, "Tctl"),
                Temperature(2, "Tdie"))
        ]);

        Assert.Equal(["Package", "CCD 1"], tctlOnly.Select(sensor => sensor.SensorName));
        Assert.Equal(["Tctl", "Package"], withTdie.Select(sensor => sensor.SensorName));
    }

    private static HwmonChip Chip(
        string                    name,
        string                    folder,
        string?                   device,
        params HwmonTemperature[] temperatures)
    {
        HwmonChip chip = new() { Name = name, Path = $"/sys/class/hwmon/{folder}", DevicePath = device };
        chip.Temperatures.AddRange(temperatures);
        return chip;
    }

    [Fact]
    public void Coretemp_Gives_Each_Package_An_Id_Only_When_There_Are_Several()
    {
        List<PlannedSensor> single = HwmonThermalProvider.Plan([
            Chip(
                "coretemp",
                "hwmon3",
                "/sys/devices/platform/coretemp.0",
                Temperature(1, "Package id 0"))
        ]);

        List<PlannedSensor> several = HwmonThermalProvider.Plan([
            Chip(
                "coretemp",
                "hwmon3",
                "/sys/devices/platform/coretemp.0",
                Temperature(1, "Package id 0")),
            Chip(
                "coretemp",
                "hwmon4",
                "/sys/devices/platform/coretemp.1",
                Temperature(1, "Physical id 1"))
        ]);

        Assert.Equal(string.Empty, Assert.Single(single).ComponentId);
        Assert.Equal(["0", "1"], several.Select(sensor => sensor.ComponentId));
        Assert.All(several, sensor => Assert.Equal("Package", sensor.SensorName));
    }

    [Fact]
    public void Coretemp_Reports_The_Package_And_Cores_With_Their_Critical_Limit()
    {
        List<PlannedSensor> sensors = HwmonThermalProvider.Plan([
            Chip(
                "coretemp",
                "hwmon3",
                "/sys/devices/platform/coretemp.0",
                Temperature(
                    1,
                    "Package id 0",
                    100,
                    100),
                Temperature(
                    2,
                    "Core 0",
                    100,
                    100))
        ]);

        Assert.Equal(["Package", "Core 0"], sensors.Select(sensor => sensor.SensorName));
        Assert.All(sensors, sensor => Assert.Equal(ThermalComponent.Cpu, sensor.Component));
        Assert.All(sensors, sensor => Assert.Equal(100, sensor.CriticalCelsius));

        // coretemp's max is the critical limit again, not a warning below it.
        Assert.All(sensors, sensor => Assert.Null(sensor.WarningCelsius));
    }

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public void Drives_Are_Read_Under_Their_Disk_Index()
    {
        string device = Folder("devices", "nvme0");

        WriteChip(
            "hwmon0",
            "nvme",
            device,
            ("temp1_input", "38850"),
            ("temp1_label", "Composite"));

        Directory.CreateDirectory(Path.Combine(root, "block", "nvme0n1"));

        Directory.CreateSymbolicLink(Path.Combine(
            root,
            "block",
            "nvme0n1",
            "device"), device);

        List<DiskDevice> disks = [];

        HwmonThermalProvider provider = new(Hwmon.ListChips(Path.Combine(root, "hwmon")), () => disks, Path.Combine(root, "block"));

        Assert.True(provider.TryInitialise());

        // Until DiskService lists the drive, its temperature has no disk to go with.
        Assert.Empty(provider.Read());

        disks = [new DiskDevice { Index = 2, KernelName = "nvme0n1" }];

        ThermalSensor sensor = Assert.Single(provider.Read());

        Assert.Equal(ThermalComponent.Disk, sensor.Component);
        Assert.Equal("2", sensor.ComponentId);
        Assert.Equal("Composite", sensor.SensorName);
        Assert.Equal(38.85, sensor.Celsius, 3);
        Assert.Equal(ThermalSource.Hwmon, sensor.Source);
    }

    [Fact]
    public void Drives_Keep_Their_Names_When_Several_Are_Fitted()
    {
        List<PlannedSensor> sensors = HwmonThermalProvider.Plan([
            Chip(
                "nvme",
                "hwmon0",
                "/sys/devices/pci0000:00/0000:00:1d.0/0000:3d:00.0/nvme/nvme0",
                Temperature(
                    1,
                    "Composite",
                    84.85,
                    89.85)),
            Chip(
                "nvme",
                "hwmon1",
                "/sys/devices/pci0000:00/0000:00:1d.4/0000:3e:00.0/nvme/nvme1",
                Temperature(1, "Composite")),
            Chip(
                "drivetemp",
                "hwmon2",
                "/sys/devices/pci0000:00/0000:00:17.0/ata1/host0/target0:0:0/0:0:0:0",
                Temperature(1, null)),
            Chip(
                "nvme",
                "hwmon3",
                null,
                Temperature(1, "Composite"))
        ]);

        Assert.Equal(["Composite", "Composite", "Drive"], sensors.Select(sensor => sensor.SensorName));
        Assert.All(sensors, sensor => Assert.Equal(ThermalComponent.Disk, sensor.Component));
        Assert.All(sensors, sensor => Assert.NotNull(sensor.DiskDevicePath));
        Assert.Equal(84.85, sensors[0].WarningCelsius);
        Assert.Equal(89.85, sensors[0].CriticalCelsius);
    }

    [Theory]
    [InlineData("-273150")]
    [InlineData("65261850")]
    public void Drives_Without_A_Real_Temperature_Are_Left_Out(string millidegrees)
    {
        string device = Folder("devices", "nvme0");

        WriteChip(
            "hwmon0",
            "nvme",
            device,
            ("temp1_input", millidegrees),
            ("temp1_label", "Composite"));

        Directory.CreateDirectory(Path.Combine(root, "block", "nvme0n1"));

        Directory.CreateSymbolicLink(Path.Combine(
            root,
            "block",
            "nvme0n1",
            "device"), device);

        HwmonThermalProvider provider = new(
            Hwmon.ListChips(Path.Combine(root, "hwmon")),
            () => [new DiskDevice { Index = 0, KernelName = "nvme0n1" }],
            Path.Combine(root, "block"));

        Assert.True(provider.TryInitialise());
        Assert.Empty(provider.Read());
    }

    [Fact]
    public void Fans_Without_A_Name_Or_Range_Appear_Once_They_Spin()
    {
        string chip = WriteChip(
            "hwmon2",
            "nct6798",
            null,
            ("fan1_input", "0"),
            ("fan2_input", "0"),
            ("fan2_max", "3000"));

        HwmonFanReader reader = new();
        reader.SetChips(Hwmon.ListChips(Path.Combine(root, "hwmon")));

        Assert.Equal(["nct6798 fan 2"], reader.Read().Select(fan => fan.Name));

        File.WriteAllText(Path.Combine(chip, "fan1_input"), "850\n");
        Assert.Equal(["nct6798 fan 1", "nct6798 fan 2"], reader.Read().Select(fan => fan.Name));

        // A fan that has stopped stays listed, at 0 RPM.
        File.WriteAllText(Path.Combine(chip, "fan1_input"), "0\n");

        FanReading stopped = reader.Read()[0];

        Assert.Equal("nct6798 fan 1", stopped.Name);
        Assert.Equal(0, stopped.Rpm);
    }

    private string Folder(params string[] parts)
    {
        string path = Path.Combine([root, .. parts]);
        Directory.CreateDirectory(path);
        return path;
    }

    [Theory]
    [InlineData(null, "GPU")]
    [InlineData("edge", "Edge")]
    [InlineData("junction", "Junction")]
    [InlineData("mem", "Memory")]
    [InlineData("vram", "Memory")]
    [InlineData("pkg", "Package")]
    [InlineData("hotspot", "Hotspot")]
    public void Gpu_Labels_Are_Named_As_On_Windows(string? label, string expected) =>
        Assert.Equal(expected, HwmonThermalProvider.GpuSensorName(label));

    [Fact]
    public void Gpu_Sensors_Belong_To_The_Gpu_On_Their_Pci_Device()
    {
        List<PlannedSensor> sensors = HwmonThermalProvider.Plan([
            Chip(
                "amdgpu",
                "hwmon5",
                GpuDevice,
                Temperature(1, "edge"),
                Temperature(2, "junction"),
                Temperature(3, "mem")),
            Chip(
                "nouveau",
                "hwmon6",
                "/sys/devices/platform/soc/gpu",
                Temperature(1, null))
        ]);

        Assert.Equal(["Edge", "Junction", "Memory"], sensors.Select(sensor => sensor.SensorName));
        Assert.All(sensors, sensor => Assert.Equal(GpuLuid.ToString(), sensor.ComponentId));
        Assert.All(sensors, sensor => Assert.Equal(GpuDevice, sensor.GpuDevicePath));
    }

    [Theory]
    [InlineData("temp1_input", "temp", true, 1)]
    [InlineData("fan12_input", "fan", true, 12)]
    [InlineData("temp1_label", "temp", false, 0)]
    [InlineData("temp_input", "temp", false, 0)]
    [InlineData("fan1_input", "temp", false, 0)]
    public void Hwmon_Finds_The_Number_Of_An_Input(
        string file,
        string kind,
        bool   found,
        int    number)
    {
        Assert.Equal(found, Hwmon.TryParseInput(file, kind, out int actual));
        Assert.Equal(number, actual);
    }

    [Fact]
    public void Hwmon_Lists_Chips_In_Number_Order_With_Their_Labels_And_Limits()
    {
        WriteChip(
            "hwmon10",
            "nct6798",
            null,
            ("temp1_input", "35000"),
            ("temp1_label", "SYSTIN"),
            ("temp1_max", "80000"),
            ("temp1_crit", "0"),
            ("temp10_input", "40000"),
            ("temp2_input", "41000"),
            ("temp2_max", "255000"),
            ("fan2_input", "900"),
            ("fan2_min", "300"),
            ("fan1_input", "0"));

        WriteChip(
            "hwmon2",
            "coretemp",
            Folder("devices", "coretemp.0"),
            ("temp1_input", "45000"));

        Folder("hwmon", "power");

        List<HwmonChip> chips = Hwmon.ListChips(Path.Combine(root, "hwmon"));

        Assert.Equal(["coretemp", "nct6798"], chips.Select(chip => chip.Name));
        Assert.Equal(Path.Combine(root, "devices", "coretemp.0"), chips[0].DevicePath);
        Assert.Null(chips[1].DevicePath);

        HwmonChip nct = chips[1];

        Assert.Equal([1, 2, 10], nct.Temperatures.Select(temperature => temperature.Number));
        Assert.Equal("SYSTIN", nct.Temperatures[0].Label);
        Assert.Equal(80, nct.Temperatures[0].MaxCelsius);
        Assert.Null(nct.Temperatures[0].CriticalCelsius);
        Assert.Null(nct.Temperatures[1].MaxCelsius);

        Assert.Equal([1, 2], nct.Fans.Select(fan => fan.Number));
        Assert.Equal(300, nct.Fans[1].MinRpm);
        Assert.Equal(0, nct.Fans[1].MaxRpm);
    }

    [Fact]
    public void Hwmon_Lists_Nothing_Without_The_Folder() =>
        Assert.Empty(Hwmon.ListChips(Path.Combine(root, "missing")));

    [Fact]
    public void Hwmon_Reads_An_Old_Driver_From_Its_Device_Folder()
    {
        string device = Folder("devices", "w83627hf.656");

        File.WriteAllText(Path.Combine(device, "name"), "w83627hf\n");
        File.WriteAllText(Path.Combine(device, "temp1_input"), "30000\n");
        Folder("hwmon", "hwmon0");

        Directory.CreateSymbolicLink(Path.Combine(
            root,
            "hwmon",
            "hwmon0",
            "device"), device);

        HwmonChip chip = Assert.Single(Hwmon.ListChips(Path.Combine(root, "hwmon")));

        Assert.Equal("w83627hf", chip.Name);
        Assert.Equal(1, Assert.Single(chip.Temperatures).Number);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(0L, null)]
    [InlineData(-274000L, null)]
    [InlineData(255000L, null)]
    [InlineData(100000L, 100.0)]
    [InlineData(84850L, 84.85)]
    public void Hwmon_Treats_Unset_And_Implausible_Limits_As_None(long? millidegrees, double? expected) =>
        Assert.Equal(expected, Hwmon.ToLimitCelsius(millidegrees));

    [Fact]
    public void Inputs_That_Read_As_Unconnected_Are_Left_Out()
    {
        WriteChip(
            "hwmon2",
            "nct6798",
            null,
            ("temp1_input", "0"),
            ("temp2_input", "35500"),
            ("temp3_input", "127000"));

        HwmonThermalProvider provider = new(Hwmon.ListChips(Path.Combine(root, "hwmon")), () => []);

        Assert.True(provider.TryInitialise());

        ThermalSensor sensor = Assert.Single(provider.Read());

        Assert.Equal(ThermalComponent.Other, sensor.Component);
        Assert.Equal("nct6798 temp2", sensor.SensorName);
        Assert.Equal(35.5, sensor.Celsius);
    }

    [SkippableFact]
    public void Live_Coretemp_Reports_The_Package()
    {
        List<HwmonChip> chips = Hwmon.ListChips();

        Skip.If(chips.All(chip => chip.Name != "coretemp"), "no coretemp chip");

        HwmonThermalProvider provider = new(chips, () => []);

        Assert.True(provider.TryInitialise());

        List<ThermalSensor> sensors = [.. provider.Read()];

        foreach (ThermalSensor sensor in sensors) {
            output.WriteLine($"{sensor.Component}/{sensor.ComponentId} '{sensor.SensorName}' {sensor.Celsius:0.0}C crit {sensor.CriticalCelsius}");
        }

        ThermalSensor package = Assert.Single(sensors, sensor => sensor is { Component: ThermalComponent.Cpu, SensorName: "Package" });

        Assert.True(package.Celsius is > 0 and < 127);
        Assert.True(package.CriticalCelsius > 0);
    }

    [SkippableFact]
    public void Live_Drive_Temperature_Goes_With_Its_Disk()
    {
        Skip.If(Hwmon.ListChips().All(chip => chip.Name != "nvme"), "no nvme chip");

        ServiceController controller = new() { Delay = MinimumDelay };
        using SnapshotRecorder snapshots = new(controller);

        controller.AddService(new CpuService());
        controller.AddService(new GpuService());
        controller.AddService(new DiskService());
        controller.AddService(new ThermalService { Delay = MinimumDelay });
        controller.Start();

        SystemSnapshot? latest = snapshots.WaitForUpdates(
            snapshot => snapshot.Thermal?.Metrics.Sensors.Any(sensor => sensor.Component == ThermalComponent.Disk) == true ? snapshot.Thermal : null,
            count: 1);

        controller.Stop();

        ThermalSensor drive = latest!.Thermal!.Metrics.Sensors.First(sensor => sensor.Component == ThermalComponent.Disk);
        DiskDevice disk     = latest.Disk!.Specs.Devices.Single(device => device.Index.ToString() == drive.ComponentId);

        output.WriteLine($"{disk.KernelName} {disk.Model}: '{drive.SensorName}' {drive.Celsius:0.0}C");

        Assert.StartsWith("nvme", disk.KernelName);
        Assert.Equal("Composite", drive.SensorName);
    }

    [SkippableFact]
    public void Live_Fans_Report_Their_Range()
    {
        List<HwmonChip> chips = Hwmon.ListChips();

        Skip.If(chips.All(chip => chip.Fans.Count == 0), "no fans");

        HwmonFanReader reader = new();
        reader.SetChips(chips);

        List<FanReading> fans = reader.Read();

        foreach (FanReading fan in fans) {
            output.WriteLine($"{fan.Name}: {fan.Rpm} RPM ({fan.MinRpm}-{fan.MaxRpm})");
        }

        Assert.NotEmpty(fans);
        Assert.All(fans, fan => Assert.True(fan.Rpm >= 0));
    }

    [Fact]
    public void Memory_Modules_Are_Numbered()
    {
        List<PlannedSensor> sensors = HwmonThermalProvider.Plan([
            Chip(
                "jc42",
                "hwmon7",
                "/sys/devices/pci0000:00/0000:00:1f.4/i2c-0/0-0018",
                Temperature(1, null)),
            Chip(
                "spd5118",
                "hwmon8",
                "/sys/devices/pci0000:00/0000:00:1f.4/i2c-0/0-0051",
                Temperature(1, null))
        ]);

        Assert.Equal(["DIMM 1", "DIMM 2"], sensors.Select(sensor => sensor.SensorName));
        Assert.All(sensors, sensor => Assert.Equal(ThermalComponent.Memory, sensor.Component));
    }

    [Fact]
    public void Other_Chips_Say_Which_Chip_A_Repeated_Name_Is_From()
    {
        List<PlannedSensor> sensors = HwmonThermalProvider.Plan([
            Chip(
                "acpitz",
                "hwmon0",
                "/sys/devices/LNXSYSTM:00/LNXTHERM:00",
                Temperature(1, null)),
            Chip(
                "acpitz",
                "hwmon1",
                "/sys/devices/LNXSYSTM:00/LNXTHERM:01",
                Temperature(1, null)),
            Chip(
                "nct6798",
                "hwmon2",
                "/sys/devices/platform/nct6775.656",
                Temperature(1, "SYSTIN"))
        ]);

        Assert.Equal(["acpitz temp1", "acpitz temp1 (hwmon1)", "nct6798 SYSTIN"], sensors.Select(sensor => sensor.SensorName));
        Assert.All(sensors, sensor => Assert.True(sensor.CheckPlausible));
    }

    [Fact]
    public void Power_Supply_Chips_Are_Batteries_Unless_A_Peripheral_Has_Them()
    {
        string battery   = Folder("devices", "power_supply", "BAT0");
        string headphone = Folder("devices", "power_supply", "hidpp_battery_0");

        File.WriteAllText(Path.Combine(battery, "type"), "Battery\n");
        File.WriteAllText(Path.Combine(headphone, "type"), "Battery\n");
        File.WriteAllText(Path.Combine(headphone, "scope"), "Device\n");

        List<PlannedSensor> sensors = HwmonThermalProvider.Plan([
            Chip(
                "BAT0",
                "hwmon1",
                battery,
                Temperature(1, null)),
            Chip(
                "hidpp_battery_0",
                "hwmon2",
                headphone,
                Temperature(1, null))
        ]);

        PlannedSensor sensor = Assert.Single(sensors);

        Assert.Equal(ThermalComponent.Battery, sensor.Component);
        Assert.Equal("BAT0", sensor.SensorName);
    }

    [Fact]
    public void Smc_Gpu_Readings_Go_With_The_Discrete_Gpu()
    {
        GpuDevice integrated = new() { AdapterLuid = 0x10, AdapterType = "Integrated" };
        GpuDevice discrete   = new() { AdapterLuid = 0x100, AdapterType = GpuDeviceParser.DiscreteAdapterType };

        Assert.Equal("256", SmcHwmonThermalProvider.GpuId([integrated, discrete]));
        Assert.Equal("16", SmcHwmonThermalProvider.GpuId([integrated]));
        Assert.Equal(string.Empty, SmcHwmonThermalProvider.GpuId([]));
    }

    [Theory]
    [InlineData("CPU Proximity Temperature (TC0P)", true, "TC0P")]
    [InlineData("Battery 1 (TB1T)", true, "TB1T")]
    [InlineData("temp", false, "")]
    [InlineData("CPU (TC0P", false, "")]
    [InlineData(null, false, "")]
    public void Smc_Keys_Are_Read_From_The_End_Of_The_Label(string? label, bool found, string key)
    {
        Assert.Equal(found, SmcHwmonThermalProvider.TryGetKey(label, out string actual));
        Assert.Equal(key, actual);
    }

    [Fact]
    public void Smc_Needs_The_Macsmc_Chip()
    {
        SmcHwmonThermalProvider provider = new([Chip(
            "coretemp",
            "hwmon3",
            null,
            Temperature(1, "Package id 0"))], () => []);

        Assert.False(provider.TryInitialise());
        Assert.Contains(SmcHwmonThermalProvider.ChipName, provider.Diagnostic);
    }

    [SkippableFact]
    public void Smc_Reports_The_Hottest_Reading_Of_Each_Group()
    {
        Skip.If(RuntimeInformation.OSArchitecture == Architecture.Arm64, "the keys below are an Intel Mac's");

        WriteChip(
            "hwmon4",
            SmcHwmonThermalProvider.ChipName,
            null,
            ("temp1_input", "55000"),
            ("temp1_label", "CPU Core 1 (TC1C)"),
            ("temp2_input", "61000"),
            ("temp2_label", "CPU Core 2 (TC2C)"),
            ("temp3_input", "30000"),
            ("temp3_label", "Battery 0 (TB0T)"),
            ("temp4_input", "40000"),
            ("temp4_label", "Thunderbolt Proximity (THSP)"));

        SmcHwmonThermalProvider provider = new(Hwmon.ListChips(Path.Combine(root, "hwmon")), () => []);

        Assert.True(provider.TryInitialise());
        Assert.Equal("OK, 3 of 4 keys", provider.Diagnostic);

        List<ThermalSensor> sensors = [.. provider.Read().OrderBy(sensor => sensor.Component)];

        Assert.Equal([ThermalComponent.Cpu, ThermalComponent.Battery], sensors.Select(sensor => sensor.Component));
        Assert.Equal([61.0, 30.0], sensors.Select(sensor => sensor.Celsius));
        Assert.All(sensors, sensor => Assert.Equal(SmcThermalKeys.HottestSensor, sensor.SensorName));
        Assert.All(sensors, sensor => Assert.Equal(ThermalSource.Smc, sensor.Source));
    }

    [Fact]
    public void Suspended_Gpus_Are_Not_Read()
    {
        string device = Folder(
            "devices",
            "pci0000:00",
            "0000:00:01.1",
            "0000:03:00.0");

        string status = Path.Combine(Folder(
            "devices",
            "pci0000:00",
            "0000:00:01.1",
            "0000:03:00.0",
            "power"), "runtime_status");

        File.WriteAllText(status, "suspended\n");

        WriteChip(
            "hwmon5",
            "amdgpu",
            device,
            ("temp1_input", "45000"),
            ("temp1_label", "edge"));

        HwmonThermalProvider provider = new(Hwmon.ListChips(Path.Combine(root, "hwmon")), () => []);

        Assert.True(provider.TryInitialise());
        Assert.Empty(provider.Read());

        File.WriteAllText(status, "active\n");

        ThermalSensor sensor = Assert.Single(provider.Read());

        Assert.Equal(ThermalComponent.Gpu, sensor.Component);
        Assert.Equal(GpuLuid.ToString(), sensor.ComponentId);
        Assert.Equal("Edge", sensor.SensorName);
    }

    private static HwmonTemperature Temperature(
        int     number,
        string? label,
        double? max      = null,
        double? critical = null) =>
        new(
            number,
            label,
            $"/sys/class/hwmon/hwmonX/temp{number}_input",
            max,
            critical);

    [Theory]
    [InlineData("x86_pkg_temp", ThermalComponent.Cpu)]
    [InlineData("cpu-thermal", ThermalComponent.Cpu)]
    [InlineData("TCPU", ThermalComponent.Cpu)]
    [InlineData("B0D4", ThermalComponent.Cpu)]
    [InlineData("soc_thermal", ThermalComponent.Cpu)]
    [InlineData("gpu-thermal", ThermalComponent.Gpu)]
    [InlineData("BAT0", ThermalComponent.Battery)]
    [InlineData("battery", ThermalComponent.Battery)]
    [InlineData("pch_skylake", ThermalComponent.Chipset)]
    [InlineData("ddr-thermal", ThermalComponent.Memory)]
    [InlineData("acpitz", ThermalComponent.Other)]
    [InlineData("iwlwifi_1", ThermalComponent.Other)]
    public void Thermal_Zones_Are_Classified_By_Type(string type, ThermalComponent expected) =>
        Assert.Equal(expected, ThermalZoneProvider.ClassifyZone(type));

    [Fact]
    public void Thermal_Zones_Are_Listed_In_Number_Order_With_Their_Trips()
    {
        WriteZone(
            "thermal_zone0",
            "acpitz",
            ("trip_point_0_type", "critical"),
            ("trip_point_0_temp", "119000"));

        WriteZone("thermal_zone1", "acpitz");
        WriteZone("thermal_zone2", "x86_pkg_temp");
        WriteZone("thermal_zone3", "INT3400 Thermal");
        WriteZone("thermal_zone10", "iwlwifi_1");
        Folder("thermal", "cooling_device0");

        List<ThermalZone> zones = ThermalZoneProvider.ListZones(
            Path.Combine(root, "thermal"),
            [Chip("coretemp", "hwmon3", "/sys/devices/platform/coretemp.0")]);

        Assert.Equal(["acpitz 0", "acpitz 1", "iwlwifi_1"], zones.Select(zone => zone.SensorName));
        Assert.Equal(119, zones[0].CriticalCelsius);
        Assert.Null(zones[1].CriticalCelsius);
    }

    [Fact]
    public void Thermal_Zones_Repeating_A_Chip_Are_Left_Out()
    {
        HashSet<string> chips = new(StringComparer.Ordinal) { "coretemp", "macsmc_battery" };

        Assert.True(ThermalZoneProvider.DuplicatesChip("x86_pkg_temp", chips));
        Assert.True(ThermalZoneProvider.DuplicatesChip("macsmc-battery", chips));
        Assert.False(ThermalZoneProvider.DuplicatesChip("acpitz", chips));
        Assert.False(ThermalZoneProvider.DuplicatesChip("x86_pkg_temp", new HashSet<string>()));
    }

    [Fact]
    public void Thermal_Zone_Chips_And_The_Smc_Chip_Are_Left_To_Their_Providers()
    {
        List<PlannedSensor> sensors = HwmonThermalProvider.Plan([
            Chip(
                "x86_pkg_temp",
                "hwmon0",
                $"{Hwmon.VirtualThermal}thermal_zone1",
                Temperature(1, null)),
            Chip(
                SmcHwmonThermalProvider.ChipName,
                "hwmon4",
                "/sys/devices/platform/APP0001:00",
                Temperature(1, "CPU (TC0P)"))
        ]);

        Assert.Empty(sensors);
    }

    [Fact]
    public void Thermal_Zone_Trips_Give_The_Warning_And_Critical_Limits()
    {
        Assert.Equal(
            (85.0, 105.0),
            ThermalZoneProvider.ParseTrips([("critical", 105000), ("passive", 95000), ("passive", 85000), ("active", 60000)]));

        Assert.Equal((100.0, 105.0), ThermalZoneProvider.ParseTrips([("passive", 95000), ("hot", 100000), ("critical", 105000)]));

        // The kernel's value for a trip that's off.
        Assert.Equal(((double?)null, (double?)null), ThermalZoneProvider.ParseTrips([("passive", -274000)]));
    }

    private string WriteChip(
        string                              folder,
        string                              name,
        string?                             device,
        params (string File, string Text)[] files)
    {
        string path = Folder("hwmon", folder);

        File.WriteAllText(Path.Combine(path, "name"), $"{name}\n");

        foreach ((string file, string text) in files) {
            File.WriteAllText(Path.Combine(path, file), $"{text}\n");
        }

        if (device != null) {
            Directory.CreateSymbolicLink(Path.Combine(path, "device"), device);
        }

        return path;
    }

    private void WriteZone(string folder, string type, params (string File, string Text)[] files)
    {
        string path = Folder("thermal", folder);

        File.WriteAllText(Path.Combine(path, "type"), $"{type}\n");
        File.WriteAllText(Path.Combine(path, "temp"), "40000\n");

        foreach ((string file, string text) in files) {
            File.WriteAllText(Path.Combine(path, file), $"{text}\n");
        }
    }
}
#endif
