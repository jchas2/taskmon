#if __APPLE__
using Task.Monitor.System.Services.Common;
using Task.Monitor.System.Services.Npu;

namespace Task.Monitor.System.Services.Soc;

internal sealed class ClusterPowerStateActivitySource : INeuralEngineActivitySource
{
    private const string Group    = "SoC Stats";
    private const string SubGroup = "Cluster Power States";
    private const string Active   = "ACT";

    private static bool IsMatch(IOReportChannelSample channel) =>
        channel.Group == Group
        && channel.SubGroup == SubGroup
        && channel.Name.Contains("ANE", StringComparison.Ordinal)
        && channel.States.Any(state => state.Name == Active);

    public bool IsPresent(IReadOnlyList<IOReportChannelSample> channels) => channels.Any(IsMatch);

    public NpuActivityKind Kind => NpuActivityKind.Residency;

    public string Name => SubGroup;

    public double? Ratio(IReadOnlyList<IOReportChannelSample> channels) =>
        channels
            .Where(IsMatch)
            .Select(channel => SocMetricsCalculator.Share(channel.States, state => state == Active))
            .Max();
}
#endif
