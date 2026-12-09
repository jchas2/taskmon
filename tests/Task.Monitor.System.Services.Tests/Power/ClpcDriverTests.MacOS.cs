#if __APPLE__
using System.Runtime.InteropServices;
using Task.Monitor.System.Native;
using Task.Monitor.System.Services.Power.Providers.MacOS;
using Xunit.Abstractions;

namespace Task.Monitor.System.Services.Tests.Power;

public sealed class ClpcDriverTests(ITestOutputHelper output)
{
    private const string M3ProDriver = "com.apple.driver.AppleT6030CLPC";

    [Fact]
    public void CreateChannels_Describes_Each_Report()
    {
        ClpcDriver driver = new(
            M3ProDriver,
            0x1_0000_0463,
            27,
            ClpcReportTable.TryGet(M3ProDriver, 27));

        using CFScope channels = new(driver.CreateChannels());

        Dictionary<string, object?> plist = Assert.IsType<Dictionary<string, object?>>(PropertyList.ToManaged(channels));
        List<object?>               items = Assert.IsType<List<object?>>(plist["IOReportChannels"]);

        Assert.Equal(3, items.Count);

        Dictionary<string, object?> cpu = Assert.IsType<Dictionary<string, object?>>(items[0]);

        Assert.Equal(0x1_0000_0463L,     cpu["DriverID"]);
        Assert.Equal("AppleCLPC",       cpu["DriverName"]);
        Assert.Equal("CLPC",            cpu["IOReportGroupName"]);
        Assert.Equal("Energy Counters", cpu["IOReportSubGroupName"]);

        Assert.Equal([0x0000_0010_BE03_A01AL, 0x1_0002_0001L, "CPU Energy"], Assert.IsType<List<object?>>(cpu["LegendChannel"]));
        Assert.Equal(0x0300_0076_0000_0000L, Assert.IsType<Dictionary<string, object?>>(cpu["IOReportChannelInfo"])["IOReportChannelUnit"]);
    }

    [Fact]
    public void CreateChannels_Is_Nothing_Without_Reports()
    {
        ClpcDriver driver = new(
            M3ProDriver,
            1,
            26,
            null);

        Assert.Equal(nint.Zero, driver.CreateChannels());
    }

    [SkippableFact]
    public void Current_Finds_The_Installed_Driver()
    {
        Skip.IfNot(RuntimeInformation.ProcessArchitecture == Architecture.Arm64, "Needs Apple Silicon");

        ClpcDriver driver = ClpcDriver.Current!;

        output.WriteLine($"{driver.Bundle} on macOS {driver.OsMajor}, {driver.Reports?.Count ?? 0} reports");

        Assert.StartsWith("com.apple.driver.AppleT", driver.Bundle);
        Assert.True(driver.OsMajor >= 26);
    }

    [Theory]
    [InlineData("27.0.1", 27)]
    [InlineData("26.2",   26)]
    [InlineData("27",     27)]
    [InlineData("",       0)]
    [InlineData(null,     0)]
    [InlineData("x.1",    0)]
    public void ParseOsMajor_Reads_The_Major_Version(string? version, int major)
    {
        Assert.Equal(major, ClpcDriver.ParseOsMajor(version));
    }
}
#endif
