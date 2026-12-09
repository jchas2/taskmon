#if __APPLE__
using Task.Monitor.System.Services.Common;
using Task.Monitor.System.Services.Npu;
using Task.Monitor.System.Services.Soc;

namespace Task.Monitor.System.Services.Tests.Soc;

public sealed class NeuralEngineActivityTests
{
    private sealed class FakeSource(string name, bool present, double?[] ratios) : INeuralEngineActivitySource
    {
        public int Calls { get; private set; }

        public bool IsPresent(IReadOnlyList<IOReportChannelSample> channels) => present;

        public NpuActivityKind Kind => NpuActivityKind.Residency;

        public string Name => name;

        public double? Ratio(IReadOnlyList<IOReportChannelSample> channels) => ratios[Math.Min(Calls++, ratios.Length - 1)];
    }

    [Fact]
    public void Sample_Chooses_Again_When_The_Source_Stops()
    {
        FakeSource           stopping = new("stopping", true, [0.4, null]);
        FakeSource           fallback = new("fallback", true, [0.7]);
        NeuralEngineActivity activity = new(nameof(NeuralEngineActivityTests), [stopping, fallback]);

        Assert.Equal("stopping", activity.Sample([])!.Value.Source);

        NeuralEngineActivitySample second = activity.Sample([])!.Value;

        Assert.Equal("fallback", second.Source);
        Assert.Equal(0.7, second.Ratio);
    }

    [Fact]
    public void Sample_Is_Null_Without_A_Source_That_Has_Data()
    {
        NeuralEngineActivity activity = new(
            nameof(NeuralEngineActivityTests),
            [new FakeSource("missing", false, [0.5]), new FakeSource("dead", true, [null])]);

        Assert.Null(activity.Sample([]));
    }

    [Fact]
    public void Sample_Keeps_The_Chosen_Source()
    {
        FakeSource           dead     = new("dead", true, [null]);
        FakeSource           live     = new("live", true, [0.4, 0.6]);
        NeuralEngineActivity activity = new(nameof(NeuralEngineActivityTests), [dead, live]);

        activity.Sample([]);

        Assert.Equal(0.6, activity.Sample([])!.Value.Ratio);
        Assert.Equal(1, dead.Calls);
    }

    [Fact]
    public void Sample_Uses_The_First_Source_With_Data()
    {
        FakeSource           missing  = new("missing", false, [0.9]);
        FakeSource           dead     = new("dead", true, [null]);
        FakeSource           live     = new("live", true, [0.4]);
        FakeSource           later    = new("later", true, [0.8]);
        NeuralEngineActivity activity = new(nameof(NeuralEngineActivityTests), [missing, dead, live, later]);

        NeuralEngineActivitySample sample = activity.Sample([])!.Value;

        Assert.Equal(0.4, sample.Ratio);
        Assert.Equal("live", sample.Source);
        Assert.Equal(NpuActivityKind.Residency, sample.Kind);
        Assert.Equal(0, missing.Calls);
        Assert.Equal(0, later.Calls);
    }
}
#endif
