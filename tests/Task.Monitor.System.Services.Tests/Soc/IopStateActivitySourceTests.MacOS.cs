#if __APPLE__
using Task.Monitor.System.Services.Common;
using Task.Monitor.System.Services.Npu;
using Task.Monitor.System.Services.Soc;

namespace Task.Monitor.System.Services.Tests.Soc;

public sealed class IopStateActivitySourceTests
{
    [Fact]
    public void IsPresent_Needs_The_Neural_Engine_Iop()
    {
        IopStateActivitySource source = new();

        Assert.True(source.IsPresent([Status("ANE", [("Off", 1)])]));
        Assert.False(source.IsPresent([Status("SMC", [("Off", 1)])]));
    }

    // On the M3 Pro the IOP stays Running for about 5 s after the last job while drawing nothing, so the
    // share is time powered rather than load.
    [Fact]
    public void Kind_Is_Powered()
    {
        Assert.Equal(NpuActivityKind.Powered, new IopStateActivitySource().Kind);
    }

    [Fact]
    public void Ratio_Is_Null_For_A_Channel_That_Never_Counts()
    {
        IopStateActivitySource source = new();

        Assert.Null(source.Ratio([Status("ANE", [("Off", 0), ("Running", 0)])]));
        Assert.Null(source.Ratio([]));
    }

    [Fact]
    public void Ratio_Is_The_Share_Of_Time_Running()
    {
        Assert.Equal(0.6, new IopStateActivitySource().Ratio([Status("ANE", [("Off", 40), ("Wait Vr", 0), ("Running", 60)])]));
    }

    [Fact]
    public void Ratio_Takes_The_Busiest_Engine()
    {
        double? ratio = new IopStateActivitySource().Ratio([
            Status("ANE", [("Off", 80), ("Running", 20)]),
            Status("ANE", [("Off", 30), ("Running", 70)]),
        ]);

        Assert.Equal(0.7, ratio);
    }

    private static IOReportChannelSample Status(string group, (string Name, long Residency)[] states) =>
        new(
            group,
            "IOP State",
            "status",
            0,
            states);
}
#endif
