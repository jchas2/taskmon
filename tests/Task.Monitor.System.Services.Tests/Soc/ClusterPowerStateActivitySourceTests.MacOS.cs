#if __APPLE__
using Task.Monitor.System.Services.Common;
using Task.Monitor.System.Services.Npu;
using Task.Monitor.System.Services.Soc;

namespace Task.Monitor.System.Services.Tests.Soc;

public sealed class ClusterPowerStateActivitySourceTests
{
    private static IOReportChannelSample Cluster(string name, params (string Name, long Residency)[] states) =>
        new(
            "SoC Stats",
            "Cluster Power States",
            name,
            0,
            states);

    // The M3 Pro lists only its CPU clusters here.
    [Fact]
    public void IsPresent_Needs_A_Neural_Engine_Cluster_With_An_Active_State()
    {
        ClusterPowerStateActivitySource source = new();

        Assert.False(source.IsPresent([Cluster("EACC", ("INACT", 0), ("ACT", 10)), Cluster("PACC0", ("INACT", 0), ("ACT", 10))]));
        Assert.False(source.IsPresent([Cluster("ANE0", ("OFF", 5), ("ON", 5))]));
        Assert.True(source.IsPresent([Cluster("ANE0", ("INACT", 5), ("ACT", 5))]));
    }

    [Fact]
    public void Kind_Is_Residency()
    {
        Assert.Equal(NpuActivityKind.Residency, new ClusterPowerStateActivitySource().Kind);
    }

    [Fact]
    public void Ratio_Is_The_Busiest_Cluster_Share_Of_Time_Active()
    {
        double? ratio = new ClusterPowerStateActivitySource().Ratio([
            Cluster("EACC", ("INACT", 0),  ("ACT", 100)),
            Cluster("ANE0", ("INACT", 75), ("ACT", 25)),
            Cluster("ANE1", ("INACT", 60), ("ACT", 40)),
        ]);

        Assert.Equal(0.4, ratio);
    }
}
#endif
