#if __APPLE__
using System.Runtime.InteropServices;
using Task.Monitor.System.Services.Common;
using Task.Monitor.System.Services.Power;
using Task.Monitor.System.Services.Power.Providers.MacOS;
using Xunit.Abstractions;

namespace Task.Monitor.System.Services.Tests.Power;

public sealed class ClpcEnergyPowerProviderTests(ITestOutputHelper output)
{
    private static IOReportChannelSample Delta(string group, string channel, long value) =>
        new(
            group,
            "Energy Counters",
            channel,
            value,
            [],
            "nJ");

    [Fact]
    public void ToReadings_Converts_Nanojoules_And_Skips_Other_Channels()
    {
        List<PowerReading> readings = ClpcEnergyPowerProvider.ToReadings(
            [
                Delta(ClpcDriver.Group, "ANE",        3_000_000_000),
                Delta(ClpcDriver.Group, "CPU Energy", 1_500_000_000),
                Delta(ClpcDriver.Group, "DRAM",       -5),
                Delta("PMP",            "ANE",        9_000_000_000),
            ],
            ClpcReportTable.TryGet("com.apple.driver.AppleT6030CLPC", 27)!,
            seconds: 1.5);

        Assert.Equal([PowerRails.NeuralEngine, PowerRails.Cpu], readings.Select(reading => reading.Rail));
        Assert.Equal(2.0, readings[0].Watts, precision: 9);
        Assert.Equal(1.0, readings[1].Watts, precision: 9);
        Assert.All(readings, reading => Assert.Equal(PowerSource.Clpc, reading.Source));
    }

    // A listed driver whose reports don't arrive would mean a wrong ID in the table.
    [SkippableFact]
    public void TryInitialise_Never_Fails_On_This_Mac()
    {
        Skip.IfNot(RuntimeInformation.ProcessArchitecture == Architecture.Arm64, "Needs Apple Silicon");

        using IOReportSampler sampler = new(
            nameof(ClpcEnergyPowerProviderTests),
            [],
            channelFilter: null,
            extraChannels: () => ClpcDriver.Current?.CreateChannels() ?? nint.Zero);

        ClpcEnergyPowerProvider provider = new(sampler, ClpcDriver.Current);

        bool initialised = provider.TryInitialise();

        output.WriteLine(provider.Diagnostic);

        Assert.DoesNotContain("FAILED", provider.Diagnostic);
        Assert.Equal(initialised, provider.Diagnostic.StartsWith("OK", StringComparison.Ordinal));
    }

    [Fact]
    public void TryInitialise_Reports_A_Driver_Or_Version_That_Is_Not_Listed()
    {
        ClpcDriver driver = new(
            "com.apple.driver.AppleT6030CLPC",
            1,
            26,
            null);

        using IOReportSampler   sampler  = Unused();
        ClpcEnergyPowerProvider provider = new(sampler, driver);

        Assert.False(provider.TryInitialise());
        Assert.Equal("NOT LISTED, com.apple.driver.AppleT6030CLPC on macOS 26", provider.Diagnostic);
        Assert.Empty(provider.Read());
    }

    [Fact]
    public void TryInitialise_Reports_A_Missing_Driver()
    {
        using IOReportSampler   sampler  = Unused();
        ClpcEnergyPowerProvider provider = new(sampler, null);

        Assert.False(provider.TryInitialise());
        Assert.Equal("NOT FOUND, no AppleCLPC driver", provider.Diagnostic);
    }

    private static IOReportSampler Unused() => new(
        nameof(ClpcEnergyPowerProviderTests),
        [],
        channelFilter: null,
        extraChannels: null);
}
#endif
