#if __APPLE__
using Task.Monitor.System.Services.Common;
using Task.Monitor.System.Services.Npu;
using Task.Monitor.System.Services.Soc;

namespace Task.Monitor.System.Services.Tests.Soc;

public sealed class PmpFloorActivitySourceTests
{
    private static readonly (string Group, string SubGroup, string Name) SocFloor = ("PMP", "SOC Floor", "ANE-AF-BW");
    private static readonly (string Group, string SubGroup, string Name) DcsFloor = ("PMP", "DCS Floor", "ANE-DCS-BW");

    private static IOReportChannelSample Floor(
        (string Group, string SubGroup, string Name) channel,
        (string Name, long Residency)[]              states) =>
        new(
            channel.Group,
            channel.SubGroup,
            channel.Name,
            0,
            states);

    [Theory]
    [InlineData("ANE")]
    [InlineData("ANE0")]
    [InlineData("ANE-AF-BW")]
    [InlineData("ANE1-DCS-BW")]
    [InlineData("ANE-LNK0-AF-BW")]
    [InlineData("ANE0-LNK1-DCS-BW")]
    public void IsAneChannel_Accepts_The_Engine_And_Its_Floor_Requests(string name)
    {
        Assert.True(PmpFloorActivitySource.IsAneChannel(name));
    }

    [Theory]
    [InlineData("ANE-SLOW-AF-BW")]
    [InlineData("ANE-FAST-DCS-BW")]
    [InlineData("ANE0 RD+WR")]
    [InlineData("AMCC")]
    [InlineData("XANE0")]
    public void IsAneChannel_Rejects_Other_Channels(string name)
    {
        Assert.False(PmpFloorActivitySource.IsAneChannel(name));
    }

    [Fact]
    public void IsPresent_Needs_A_Floor_Channel_In_A_Pmp_Group()
    {
        PmpFloorActivitySource source = new();

        Assert.True(source.IsPresent([Floor(SocFloor with { Group = "PMP0" }, [("VMIN", 1), ("VNOM", 0)])]));
        Assert.False(source.IsPresent([Floor(SocFloor with { SubGroup = "Energy Counters" }, [("VMIN", 1), ("VNOM", 0)])]));
        Assert.False(source.IsPresent([Floor(SocFloor with { Group = "PMPX" }, [("VMIN", 1), ("VNOM", 0)])]));
    }

    [Fact]
    public void Kind_Is_Residency()
    {
        Assert.Equal(NpuActivityKind.Residency, new PmpFloorActivitySource().Kind);
    }

    // The M3 Pro has these channels, but they never count.
    [Fact]
    public void Ratio_Is_Null_When_The_Channels_Never_Count()
    {
        Assert.Null(new PmpFloorActivitySource().Ratio([Floor(SocFloor with { Name = "ANE0" }, [("VMIN", 0), ("VNOM", 0)])]));
    }

    [Fact]
    public void Ratio_Is_The_Largest_Share_Above_The_Idle_Floor()
    {
        double? ratio = new PmpFloorActivitySource().Ratio([
            Floor(SocFloor, [("VMIN", 70), ("VNOM", 20), ("VMAX", 10)]),
            Floor(DcsFloor, [("F1", 50),   ("F2", 10),   ("F3", 40)]),
        ]);

        Assert.Equal(0.4, ratio);
    }
}
#endif
