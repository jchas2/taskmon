#if __APPLE__
using Task.Monitor.System.Services.Common;
using Task.Monitor.System.Services.Power;
using Task.Monitor.System.Services.Power.Providers.MacOS;

namespace Task.Monitor.System.Services.Tests.Power;

public sealed class PmpEnergyPowerProviderTests
{
    private static IOReportChannelSample Delta(string channel, long value) =>
        new(
            "PMP",
            "Energy Counters",
            channel,
            value,
            [],
            "mJ");

    [Fact]
    public void ToReadings_Is_Empty_Without_An_Interval()
    {
        Assert.Empty(PmpEnergyPowerProvider.ToReadings([Delta("ANE", 300)], seconds: 0));
    }

    [Fact]
    public void ToReadings_Reads_The_Neural_Engine_And_Dram()
    {
        List<PowerReading> readings = PmpEnergyPowerProvider.ToReadings(
            [Delta("ANE", 300), Delta("DRAM", 600), Delta("DCS", 50)],
            seconds: 1.5);

        Assert.Equal(0.2, readings.Single(reading => reading.Component == PowerComponent.NeuralEngine).Watts, precision: 9);
        Assert.Equal(0.4, readings.Single(reading => reading.Component == PowerComponent.Memory).Watts,       precision: 9);
        Assert.Equal(2, readings.Count);
        Assert.All(readings, reading => Assert.Equal(PowerSource.PmpEnergy, reading.Source));
    }
}
#endif
