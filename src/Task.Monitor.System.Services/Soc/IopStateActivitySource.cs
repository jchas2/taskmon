#if __APPLE__
using Task.Monitor.System.Services.Common;
using Task.Monitor.System.Services.Npu;

namespace Task.Monitor.System.Services.Soc;

internal sealed class IopStateActivitySource : INeuralEngineActivitySource
{
    private const string Group    = "ANE";
    private const string SubGroup = "IOP State";
    private const string Running  = "Running";

    private static bool IsMatch(IOReportChannelSample channel) =>
        channel.Group == Group && channel.SubGroup == SubGroup;

    public bool IsPresent(IReadOnlyList<IOReportChannelSample> channels) => channels.Any(IsMatch);

    public NpuActivityKind Kind => NpuActivityKind.Powered;

    public string Name => SubGroup;

    public double? Ratio(IReadOnlyList<IOReportChannelSample> channels) =>
        channels
            .Where(IsMatch)
            .Select(channel => SocMetricsCalculator.Share(channel.States, state => state == Running))
            .Max();
}
#endif
