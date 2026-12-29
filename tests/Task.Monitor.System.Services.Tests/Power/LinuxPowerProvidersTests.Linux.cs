#if __LINUX__
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Task.Monitor.System.Services.Common;
using Task.Monitor.System.Services.Gpu;
using Task.Monitor.System.Services.Power;
using Task.Monitor.System.Services.Power.Providers.Linux;
using Task.Monitor.System.Services.Thermal.Providers.Linux;
using Xunit.Abstractions;

namespace Task.Monitor.System.Services.Tests.Power;

[SupportedOSPlatform("linux")]
public sealed class LinuxPowerProvidersTests(ITestOutputHelper output) : IDisposable
{
    // 0000:03:00.0 as GpuService gives it: bus 3 << 8.
    private const long GpuLuid = 0x300;

    private readonly string root = Directory.CreateTempSubdirectory("taskmon-power-").FullName;

    [Fact]
    public void Battery_Gives_Nothing_On_Mains()
    {
        string battery = WriteSupply(
            "BAT0",
            ("type", "Battery"),
            ("status", "Charging"),
            ("power_now", "32000000"));

        BatteryPowerProvider provider = new(Path.Combine(root, "power_supply"));

        Assert.True(provider.TryInitialise());
        Assert.Empty(provider.Read());

        File.WriteAllText(Path.Combine(battery, "status"), "Full\n");
        Assert.Empty(provider.Read());
    }

    [Fact]
    public void Battery_Gives_The_Draw_Of_Every_Discharging_Battery()
    {
        WriteSupply(
            "BAT0",
            ("type", "Battery"),
            ("status", "Discharging"),
            ("power_now", "12500000"));

        WriteSupply(
            "BAT1",
            ("type", "Battery"),
            ("status", "Discharging"),
            ("current_now", "-1000000"),
            ("voltage_now", "12000000"));

        WriteSupply(
            "hidpp_battery_0",
            ("type", "Battery"),
            ("scope", "Device"),
            ("status", "Discharging"),
            ("power_now", "500000"));

        WriteSupply("AC", ("type", "Mains"), ("online", "0"));

        BatteryPowerProvider provider = new(Path.Combine(root, "power_supply"));

        Assert.True(provider.TryInitialise());

        PowerReading reading = Assert.Single(provider.Read());

        Assert.Equal(PowerComponent.System, reading.Component);
        Assert.Equal(PowerRails.SystemBattery, reading.Rail);
        Assert.Equal(24.5, reading.Watts, 6);
        Assert.Equal(PowerSource.Battery, reading.Source);
    }

    [Fact]
    public void Battery_Needs_A_System_Battery()
    {
        WriteSupply("AC", ("type", "Mains"), ("online", "1"));

        BatteryPowerProvider provider = new(Path.Combine(root, "power_supply"));

        Assert.False(provider.TryInitialise());
        Assert.StartsWith("NOT FOUND", provider.Diagnostic);
    }

    private static bool CanRead(string path)
    {
        try {
            File.ReadAllText(path);
            return true;
        }
        catch (UnauthorizedAccessException) {
            return false;
        }
    }

    private static HwmonChip Chip(string name, string? device, params HwmonPower[] power)
    {
        HwmonChip chip = new() { Name = name, Path = $"/sys/class/hwmon/{name}", DevicePath = device };
        chip.Power.AddRange(power);
        return chip;
    }

    public void Dispose()
    {
        // A test makes a counter unreadable; give it back so the folder can go.
        foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)) {
            File.SetUnixFileMode(file, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        }

        Directory.Delete(root, recursive: true);
    }

    [Fact]
    public void EnergyMeter_Divides_The_Energy_By_The_Time_Between_Reads()
    {
        EnergyMeter meter = new();
        long        start = Stopwatch.GetTimestamp();

        Assert.Null(meter.Watts(
            "a",
            1_000_000,
            0,
            start));

        Assert.Equal(2.0, meter.Watts(
            "a",
            3_000_000,
            0,
            start + Stopwatch.Frequency)!.Value, 6);

        Assert.Equal(0.5, meter.Watts(
            "a",
            4_000_000,
            0,
            start + Stopwatch.Frequency * 3)!.Value, 6);
    }

    [Fact]
    public void EnergyMeter_Leaves_A_Counter_It_Has_When_Seeded()
    {
        EnergyMeter meter = new();
        long        start = Stopwatch.GetTimestamp();

        meter.Seed("a", 1_000_000, start);
        meter.Seed("a", 5_000_000, start + Stopwatch.Frequency);

        Assert.Equal(1.0, meter.Watts(
            "a",
            3_000_000,
            0,
            start + Stopwatch.Frequency * 2)!.Value, 6);
    }

    [Fact]
    public void EnergyMeter_Starts_Again_After_A_Reset_Or_Forget()
    {
        EnergyMeter meter = new();
        long        start = Stopwatch.GetTimestamp();

        meter.Watts(
            "a",
            5_000_000,
            0,
            start);

        // A counter that doesn't wrap went back: the driver reset it.
        Assert.Null(meter.Watts(
            "a",
            1_000_000,
            0,
            start + Stopwatch.Frequency));

        Assert.Equal(1.0, meter.Watts(
            "a",
            2_000_000,
            0,
            start + Stopwatch.Frequency * 2)!.Value, 6);

        meter.Forget("a");

        Assert.Null(meter.Watts(
            "a",
            3_000_000,
            0,
            start + Stopwatch.Frequency * 3));
    }

    [Fact]
    public void EnergyMeter_Waits_When_Read_Too_Soon()
    {
        EnergyMeter meter = new();
        long        start = Stopwatch.GetTimestamp();

        meter.Watts(
            "a",
            0,
            0,
            start);

        Assert.Null(meter.Watts(
            "a",
            100_000,
            0,
            start + Stopwatch.Frequency / 10));

        // The next read spans the whole second from the first.
        Assert.Equal(1.0, meter.Watts(
            "a",
            1_000_000,
            0,
            start + Stopwatch.Frequency)!.Value, 6);
    }

    [Fact]
    public void EnergyMeter_Wraps_A_Counter_At_Its_Range()
    {
        EnergyMeter meter = new();
        long        start = Stopwatch.GetTimestamp();

        meter.Watts(
            "a",
            900_000,
            1_000_000,
            start);

        Assert.Equal(0.2, meter.Watts(
            "a",
            100_000,
            1_000_000,
            start + Stopwatch.Frequency)!.Value, 6);
    }

    private string Folder(params string[] parts)
    {
        string path = Path.Combine([root, .. parts]);
        Directory.CreateDirectory(path);
        return path;
    }

    [Fact]
    public void Hwmon_Lists_Power_Averages_Before_Inputs_And_Energy_Counters_Last()
    {
        WriteChip(
            "hwmon5",
            "xe",
            null,
            ("energy1_input", "1000"),
            ("energy1_label", "card"),
            ("power2_input", "3000000"),
            ("power1_input", "2000000"),
            ("power1_average", "1500000"),
            ("power1_label", "PPT"));

        HwmonChip chip = Assert.Single(Hwmon.ListChips(Path.Combine(root, "hwmon")));

        Assert.Equal(
            [("power1_average", false), ("power2_input", false), ("energy1_input", true)],
            chip.Power.Select(input => (Path.GetFileName(input.InputPath), input.IsEnergy)));

        Assert.Equal("PPT", chip.Power[0].Label);
        Assert.Equal("card", chip.Power[2].Label);
    }

    [Fact]
    public void Hwmon_Power_Reads_A_Gpu_Unless_It_Sleeps()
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

        File.WriteAllText(status, "active\n");

        WriteChip(
            "hwmon5",
            "amdgpu",
            device,
            ("power1_average", "45000000"),
            ("power1_label", "PPT"));

        HwmonPowerProvider provider = new(Hwmon.ListChips(Path.Combine(root, "hwmon")), new EnergyMeter());

        Assert.True(provider.TryInitialise());

        PowerReading reading = Assert.Single(provider.Read());

        Assert.Equal(PowerComponent.Gpu, reading.Component);
        Assert.Equal(GpuLuid.ToString(), reading.ComponentId);
        Assert.Equal(45.0, reading.Watts, 6);
        Assert.Equal(PowerSource.Hwmon, reading.Source);

        File.WriteAllText(status, "suspended\n");
        Assert.Empty(provider.Read());
    }

    [Fact]
    public void Hwmon_Power_Takes_Gpus_And_The_Power_Meter_Only()
    {
        List<PlannedPowerInput> planned = HwmonPowerProvider.Plan([
            Chip(
                "amdgpu",
                "/sys/devices/pci0000:00/0000:00:01.1/0000:03:00.0",
                Power(1, "PPT"),
                Power(2, null)),
            Chip(HwmonPowerProvider.PowerMeterChip, "/sys/devices/LNXSYSTM:00/ACPI000D:00", Power(1, null)),
            Chip("ina3221", "/sys/devices/platform/i2c/0-0040", Power(1, "VDD_IN")),
            Chip(SmcHwmonThermalProvider.ChipName, "/sys/devices/platform/APP0001:00", Power(1, "System Total (PSTR)")),
            Chip("amdgpu", "/sys/devices/platform/soc/gpu", Power(1, "PPT"))
        ]);

        Assert.Equal(
            [(PowerComponent.Gpu, GpuLuid.ToString(), PowerSource.Hwmon), (PowerComponent.System, string.Empty, PowerSource.PowerMeter)],
            planned.Select(input => (input.Component, input.ComponentId, input.Source)));

        Assert.Equal("PPT", planned[0].Input.Label);
    }

    [Fact]
    public void Hwmon_Power_Turns_An_Energy_Counter_Into_Watts()
    {
        string device = Folder(
            "devices",
            "pci0000:00",
            "0000:00:01.1",
            "0000:03:00.0");

        string chip   = WriteChip(
            "hwmon5",
            "xe",
            device,
            ("energy1_input", "1000000"),
            ("energy1_label", "card"));

        string input  = Path.Combine(chip, "energy1_input");

        // As if the counter had been read 10 s ago.
        EnergyMeter meter = new();
        meter.Seed(input, 1_000_000, Stopwatch.GetTimestamp() - Stopwatch.Frequency * 10);

        HwmonPowerProvider provider = new(Hwmon.ListChips(Path.Combine(root, "hwmon")), meter);

        Assert.True(provider.TryInitialise());

        File.WriteAllText(input, "101000000\n");

        PowerReading reading = Assert.Single(provider.Read());

        Assert.Equal(PowerRails.Gpu, reading.Rail);
        Assert.InRange(reading.Watts, 9.5, 10.0);
    }

    [Fact]
    public void Integrated_Gpu_Readings_Go_With_The_Integrated_Gpu()
    {
        GpuDevice integrated = new() { AdapterLuid = 0x10, AdapterType = GpuDeviceParser.IntegratedAdapterType };
        GpuDevice discrete   = new() { AdapterLuid = 0x300, AdapterType = GpuDeviceParser.DiscreteAdapterType };

        Assert.Equal("16", RaplPowerProvider.IntegratedGpuId([discrete, integrated]));
        Assert.Equal(string.Empty, RaplPowerProvider.IntegratedGpuId([discrete]));
        Assert.Equal(string.Empty, RaplPowerProvider.IntegratedGpuId([]));

        Assert.Equal("768", SmcHwmonPowerProvider.DiscreteGpuId([integrated, discrete]));
        Assert.Equal(string.Empty, SmcHwmonPowerProvider.DiscreteGpuId([integrated]));
    }

    [SkippableFact]
    public void Live_Rapl_Says_Why_Without_Root()
    {
        string package = Path.Combine(RaplPowerProvider.SysClassPowercap, "intel-rapl:0", "energy_uj");

        Skip.IfNot(File.Exists(package), "no RAPL package zone");
        Skip.If(CanRead(package), "the energy counters are readable here");

        RaplPowerProvider provider = new(new EnergyMeter(), () => []);

        Assert.False(provider.TryInitialise());
        Assert.StartsWith("NOT AVAILABLE", provider.Diagnostic);
    }

    [SkippableFact]
    public void Live_Smc_Reports_The_System_Total()
    {
        List<HwmonChip> chips = Hwmon.ListChips();

        Skip.If(chips.All(chip => chip.Name != SmcHwmonThermalProvider.ChipName), "no macsmc_hwmon chip");

        SmcHwmonPowerProvider provider = new(chips, () => []);

        Assert.True(provider.TryInitialise());
        output.WriteLine(provider.Diagnostic);

        List<PowerReading> readings = [.. provider.Read()];

        foreach (PowerReading reading in readings) {
            output.WriteLine($"{reading.Component}/{reading.ComponentId} '{reading.Rail}' {reading.Watts:0.0} W");
        }

        PowerReading system = Assert.Single(readings, reading => reading.Component == PowerComponent.System);

        Assert.InRange(system.Watts, 0.5, 500);
    }

    [Fact]
    public void Nvml_Needs_An_Nvidia_Gpu()
    {
        Assert.Null(NvmlSession.Open([new GpuDevice { VendorId = 0x8086 }], out string diagnostic));
        Assert.Equal("NOT FOUND, no NVIDIA GPU", diagnostic);
    }

    private static HwmonPower Power(int number, string? label) =>
        new(
            number,
            label,
            $"/sys/class/hwmon/hwmonX/power{number}_average",
            IsEnergy: false);

    [Fact]
    public void Rapl_Adds_Up_The_Packages_Of_A_Server()
    {
        string zone0  = WriteZone("intel-rapl:0", "package-0", 1_000_000);
        string zone1  = WriteZone("intel-rapl:1", "package-1", 5_000_000);
        string memory = WriteZone("intel-rapl:0:0", "dram", 1_000_000);

        // As if the counters had been read 10 s ago.
        EnergyMeter meter   = new();
        long        earlier = Stopwatch.GetTimestamp() - Stopwatch.Frequency * 10;

        meter.Seed(Path.Combine(zone0, "energy_uj"), 1_000_000, earlier);
        meter.Seed(Path.Combine(zone1, "energy_uj"), 5_000_000, earlier);
        meter.Seed(Path.Combine(memory, "energy_uj"), 1_000_000, earlier);

        RaplPowerProvider provider = new(meter, () => [], Path.Combine(root, "powercap"));

        Assert.True(provider.TryInitialise());

        File.WriteAllText(Path.Combine(zone0, "energy_uj"), "101000000\n");
        File.WriteAllText(Path.Combine(zone1, "energy_uj"), "105000000\n");
        File.WriteAllText(Path.Combine(memory, "energy_uj"), "11000000\n");

        List<PowerReading> readings = [.. provider.Read()];

        Assert.Equal([PowerRails.Cpu, PowerRails.Dram], readings.Select(reading => reading.Rail));
        Assert.InRange(readings[0].Watts, 19.0, 20.0);
        Assert.InRange(readings[1].Watts, 0.95, 1.0);
        Assert.All(readings, reading => Assert.Equal(PowerSource.Rapl, reading.Source));
    }

    [Theory]
    [InlineData("package-0", PowerComponent.Cpu, PowerRails.Cpu)]
    [InlineData("package-1", PowerComponent.Cpu, PowerRails.Cpu)]
    [InlineData("core", PowerComponent.Cpu, PowerRails.Cores)]
    [InlineData("uncore", PowerComponent.Gpu, PowerRails.Gpu)]
    [InlineData("dram", PowerComponent.Memory, PowerRails.Dram)]
    [InlineData("psys", PowerComponent.System, PowerRails.System)]
    public void Rapl_Classifies_Its_Zones(string name, PowerComponent component, string rail) =>
        Assert.Equal((component, rail), RaplPowerProvider.Classify(name));

    [Fact]
    public void Rapl_Lists_The_Msr_Zones_Only()
    {
        WriteZone("intel-rapl:0", "package-0", 0);
        WriteZone("intel-rapl:0:0", "core", 0);
        WriteZone("intel-rapl:0:1", "uncore", 0);
        WriteZone("intel-rapl:1", "psys", 0);
        WriteZone("intel-rapl-mmio:0", "package-0", 0);
        Folder("powercap", "intel-rapl");

        List<RaplZone> zones = RaplPowerProvider.ListZones(Path.Combine(root, "powercap"));

        Assert.Equal(
            [PowerRails.Cpu, PowerRails.Cores, PowerRails.Gpu, PowerRails.System],
            zones.Select(zone => zone.Rail));

        Assert.All(zones, zone => Assert.Equal(262143328850, zone.MaxRange));
    }

    [SkippableFact]
    public void Rapl_Says_The_Counters_Need_Root()
    {
        string zone    = WriteZone("intel-rapl:0", "package-0", 1_000_000);
        string counter = Path.Combine(zone, "energy_uj");

        File.SetUnixFileMode(counter, UnixFileMode.None);
        Skip.If(CanRead(counter), "running as root, which can read any file");

        RaplPowerProvider provider = new(new EnergyMeter(), () => [], Path.Combine(root, "powercap"));

        Assert.False(provider.TryInitialise());
        Assert.Equal("NOT AVAILABLE, the energy counters can only be read as root since kernel 5.10", provider.Diagnostic);
    }

    [SkippableFact]
    public void Smc_Power_Gives_The_Discrete_Gpu_Keys_To_The_Discrete_Gpu()
    {
        Skip.If(RuntimeInformation.OSArchitecture == Architecture.Arm64, "the keys below are an Intel Mac's");

        WriteChip(
            "hwmon4",
            SmcHwmonThermalProvider.ChipName,
            null,
            ("power1_input", "250000"),
            ("power1_label", "CPU GFX (PCPG)"),
            ("power2_input", "18000000"),
            ("power2_label", "GPU Total (PGTR)"));

        GpuDevice integrated = new() { AdapterLuid = 0x10, AdapterType = GpuDeviceParser.IntegratedAdapterType };
        GpuDevice discrete   = new() { AdapterLuid = GpuLuid, AdapterType = GpuDeviceParser.DiscreteAdapterType };

        List<GpuDevice> gpus = [integrated, discrete];

        SmcHwmonPowerProvider provider = new(Hwmon.ListChips(Path.Combine(root, "hwmon")), () => gpus);

        Assert.True(provider.TryInitialise());

        Assert.Equal([("16", 0.25), ("768", 18.0)], provider.Read().Select(reading => (reading.ComponentId, reading.Watts)));

        // A MacBook Pro's firmware can hide the integrated GPU: PCPG then goes with no GPU.
        gpus = [discrete];
        Assert.Equal([(string.Empty, 0.25), ("768", 18.0)], provider.Read().Select(reading => (reading.ComponentId, reading.Watts)));

        // Without a discrete GPU, its keys would merge with PCPG under the same GPU.
        gpus = [integrated];
        Assert.Equal([("16", 0.25)], provider.Read().Select(reading => (reading.ComponentId, reading.Watts)));
    }

    [SkippableFact]
    public void Smc_Power_Reads_Its_Rails_From_The_Labels()
    {
        Skip.If(RuntimeInformation.OSArchitecture == Architecture.Arm64, "the keys below are an Intel Mac's");

        WriteChip(
            "hwmon4",
            SmcHwmonThermalProvider.ChipName,
            null,
            ("power1_input", "9584912"),
            ("power1_label", "System Total, 1 s Delayed (PSTR)"),
            ("power2_input", "328125"),
            ("power2_label", "CPU GFX (PCPG)"),
            ("power3_input", "1000000"),
            ("power3_label", "No key here"));

        GpuDevice integrated = new() { AdapterLuid = 0x10, AdapterType = GpuDeviceParser.IntegratedAdapterType };

        SmcHwmonPowerProvider provider = new(Hwmon.ListChips(Path.Combine(root, "hwmon")), () => [integrated]);

        Assert.True(provider.TryInitialise());

        List<PowerReading> readings = [.. provider.Read()];

        Assert.Equal([PowerComponent.System, PowerComponent.Gpu], readings.Select(reading => reading.Component));
        Assert.Equal(9.584912, readings[0].Watts, 6);
        Assert.Equal("16", readings[1].ComponentId);
        Assert.All(readings, reading => Assert.Equal(PowerSource.Smc, reading.Source));
    }

    [Fact]
    public void Smc_Power_Takes_Each_Rails_First_Key_Above_Zero()
    {
        Dictionary<string, (string InputPath, long Microwatts)> keys = new() {
            ["PSTR"] = ("pstr", 9_500_000),
            ["PCPT"] = ("pcpt", 0),
            ["PCPR"] = ("pcpr", 4_700_000),
            ["PCPC"] = ("pcpc", 1_700_000),
            ["PCPG"] = ("pcpg", 300_000),
            ["PM0C"] = ("pm0c", 600_000),
            ["PZ1G"] = ("pz1g", 7_000_000)
        };

        Assert.Equal(
            [(PowerRails.System, "pstr"), (PowerRails.Cpu, "pcpr"), (PowerRails.Cores, "pcpc"), (PowerRails.Gpu, "pcpg"), (PowerRails.Dram, "pm0c")],
            SmcHwmonPowerProvider.SelectRails(keys, appleSilicon: false).Select(rail => (rail.Rail, rail.InputPath)));

        Assert.Equal(
            [(PowerRails.System, "pstr")],
            SmcHwmonPowerProvider.SelectRails(keys, appleSilicon: true).Select(rail => (rail.Rail, rail.InputPath)));

        // A Mac with a discrete GPU and other names for its totals.
        Dictionary<string, (string InputPath, long Microwatts)> others = new() {
            ["PSTR"] = ("pstr", 40_000_000),
            ["PCTR"] = ("pctr", 12_000_000),
            ["PCPG"] = ("pcpg", 0),
            ["PGTR"] = ("pgtr", 0),
            ["PG0R"] = ("pg0r", 18_000_000),
            ["PMTR"] = ("pmtr", 2_000_000)
        };

        Assert.Equal(
            [(PowerRails.System, false, "pstr"), (PowerRails.Cpu, false, "pctr"), (PowerRails.Gpu, true, "pg0r"), (PowerRails.Dram, false, "pmtr")],
            SmcHwmonPowerProvider.SelectRails(others, appleSilicon: false).Select(rail => (rail.Rail, rail.DiscreteGpu, rail.InputPath)));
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

    private string WriteSupply(string name, params (string File, string Text)[] files)
    {
        string path = Folder("power_supply", name);

        foreach ((string file, string text) in files) {
            File.WriteAllText(Path.Combine(path, file), $"{text}\n");
        }

        return path;
    }

    private string WriteZone(string folder, string name, long microjoules)
    {
        string path = Folder("powercap", folder);

        File.WriteAllText(Path.Combine(path, "name"), $"{name}\n");
        File.WriteAllText(Path.Combine(path, "energy_uj"), $"{microjoules}\n");
        File.WriteAllText(Path.Combine(path, "max_energy_range_uj"), "262143328850\n");

        return path;
    }
}
#endif
