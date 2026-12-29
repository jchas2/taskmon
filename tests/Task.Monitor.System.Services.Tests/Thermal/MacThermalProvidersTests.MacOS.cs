#if __APPLE__
using Task.Monitor.Interop.Mach;
using Task.Monitor.System.Native;
using Task.Monitor.System.Services.Cpu;
using Task.Monitor.System.Services.Disk;
using Task.Monitor.System.Services.Gpu;
using Task.Monitor.System.Services.Thermal;
using Task.Monitor.System.Services.Thermal.Providers.MacOS;
using Xunit.Abstractions;

namespace Task.Monitor.System.Services.Tests.Thermal;

public sealed class MacThermalProvidersTests(ITestOutputHelper output)
{
    private const int MinimumDelay = 500;

    [Fact]
    public void InternalDiskId_Picks_The_Fixed_Apple_Fabric_Disk()
    {
        DiskDevice[] disks = [
            new() { Index = 4, BusType = "USB" },
            new() { Index = 6, BusType = "Apple Fabric", IsRemovable = true },
            new() { Index = 0, BusType = "Apple Fabric" },
        ];

        Assert.Equal("0", HidThermalProvider.InternalDiskId(disks));
        Assert.Null(HidThermalProvider.InternalDiskId([new DiskDevice { Index = 2, BusType = "USB" }]));
    }

    [Theory]
    [InlineData("NAND CH0 temp", true)]
    [InlineData("NAND CH1 temp", true)]
    [InlineData("PMU tdie1",     false)]
    [InlineData(null,            false)]
    public void IsNandSensor_Matches_The_Nand_Channels(string? product, bool expected)
    {
        Assert.Equal(expected, HidThermalProvider.IsNandSensor(product));
    }

    [SkippableFact]
    public void ThermalService_Publishes_Cpu_Temperatures_Fans_And_Pressure()
    {
        using (SmcConnection? smc = SmcConnection.Open()) {
            Skip.If(smc is null, "AppleSMC is not available");
        }

        ServiceController controller = new() { Delay = MinimumDelay };
        using SnapshotRecorder snapshots = new(controller);

        controller.AddService(new CpuService());
        controller.AddService(new GpuService());
        controller.AddService(new DiskService());
        controller.AddService(new ThermalService { Delay = MinimumDelay });
        controller.Start();

        SystemSnapshot? latest = snapshots.WaitForUpdates(snapshot => snapshot.Thermal, count: 3);
        controller.Stop();

        ThermalMetrics metrics = latest!.Thermal!.Metrics;

        foreach (ThermalSensor sensor in metrics.Sensors) {
            output.WriteLine($"{sensor.Component}/{sensor.ComponentId} {sensor.SensorName} {sensor.Celsius:0.0}C via {sensor.Source}");
        }

        foreach (FanReading fan in metrics.Fans) {
            output.WriteLine($"{fan.Name} {fan.Rpm:0} rpm ({fan.MinRpm:0}-{fan.MaxRpm:0})");
        }

        output.WriteLine($"pressure: {metrics.Pressure}");

        Assert.Contains(metrics.Sensors, sensor =>
            sensor is { Component: ThermalComponent.Cpu, Source: ThermalSource.Smc, Celsius: > 10 and < 110 });
        Assert.NotNull(metrics.Pressure);
        Assert.All(metrics.Fans, fan => Assert.True(fan.MaxRpm >= fan.MinRpm));
    }

    [Theory]
    [InlineData(0UL, ThermalPressure.Nominal)]
    [InlineData(1UL, ThermalPressure.Moderate)]
    [InlineData(2UL, ThermalPressure.Heavy)]
    [InlineData(3UL, ThermalPressure.Trapping)]
    [InlineData(4UL, ThermalPressure.Sleeping)]
    public void ToPressure_Maps_The_Notify_Levels(ulong level, ThermalPressure expected)
    {
        Assert.Equal(expected, ThermalPressureMonitor.ToPressure(level));
    }

    [Fact]
    public void ToPressure_Returns_Null_For_An_Unknown_Level()
    {
        Assert.Null(ThermalPressureMonitor.ToPressure(10));
    }
}
#endif
