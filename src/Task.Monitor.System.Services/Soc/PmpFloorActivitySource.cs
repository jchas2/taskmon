#if __APPLE__
using Task.Monitor.System.Services.Common;
using Task.Monitor.System.Services.Npu;

namespace Task.Monitor.System.Services.Soc;

internal sealed class PmpFloorActivitySource : INeuralEngineActivitySource
{
    private const string Digits = "0123456789";

    private static readonly HashSet<string> IdleStates = ["OFF", "IDLE", "DOWN", "SLEEP", "VMIN", "F1", "F2", "0%"];

    // "ANE", "ANE0" and the performance-floor requests "ANE-AF-BW", "ANE1-DCS-BW", "ANE-LNK0-AF-BW".
    internal static bool IsAneChannel(string name)
    {
        if (!name.StartsWith("ANE", StringComparison.Ordinal)) {
            return false;
        }

        ReadOnlySpan<char> rest = name.AsSpan(3).TrimStart(Digits);

        if (rest.IsEmpty) {
            return true;
        }

        if (rest.StartsWith("-LNK", StringComparison.Ordinal)) {
            rest = rest[4..].TrimStart(Digits);
        }

        return rest is "-AF-BW" or "-DCS-BW";
    }

    private static bool IsMatch(IOReportChannelSample channel) =>
        IsPmpGroup(channel.Group)
        && channel.SubGroup.Contains("Floor", StringComparison.Ordinal)
        && channel.States.Count > 1
        && IsAneChannel(channel.Name);

    private static bool IsPmpGroup(string group) =>
        group.StartsWith("PMP", StringComparison.Ordinal) && group.AsSpan(3).TrimStart(Digits).IsEmpty;

    public bool IsPresent(IReadOnlyList<IOReportChannelSample> channels) => channels.Any(IsMatch);

    public NpuActivityKind Kind => NpuActivityKind.Residency;

    public string Name => "PMP Floor";

    public double? Ratio(IReadOnlyList<IOReportChannelSample> channels) =>
        channels
            .Where(IsMatch)
            .Select(channel => SocMetricsCalculator.Share(channel.States, state => !IdleStates.Contains(state)))
            .Max();
}
#endif
