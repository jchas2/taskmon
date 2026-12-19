#if __APPLE__
using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.Power.Providers.MacOS;

// A block's energy is published for the package ("ANE"), for each die ("ANE0", "DIE_1_ANE") or for
// each part of a die ("ANE0_1"). Only the least detailed level present is summed, so nothing is
// counted twice.
internal static class EnergyChannelFamily
{
    private const string DiePrefix = "DIE_";
    private const string Digits    = "0123456789";

    internal static readonly (PowerComponent Component, string Rail, string Block)[] Blocks = [
        (PowerComponent.NeuralEngine, PowerRails.NeuralEngine, "ANE"),
        (PowerComponent.Memory,       PowerRails.Dram,         "DRAM"),
    ];

    public static void AddBlocks(IReadOnlyList<IOReportChannelSample> deltas, Dictionary<(PowerComponent, string), double> joules)
    {
        List<IOReportChannelSample> energy = deltas
            .Where(delta => IOReportEnergyPowerProvider.ToJoules(0, delta.Unit) is not null)
            .ToList();

        foreach ((PowerComponent component, string rail, string block) in Blocks) {
            foreach (IOReportChannelSample delta in Select(energy, block)) {
                double value = IOReportEnergyPowerProvider.ToJoules(delta.Value, delta.Unit)!.Value;

                joules[(component, rail)] = joules.GetValueOrDefault((component, rail)) + value;
            }
        }
    }

    internal static int? Rank(string channel, string block)
    {
        ReadOnlySpan<char> name = channel;
        int                rank = 0;

        if (name.StartsWith(DiePrefix, StringComparison.Ordinal)) {
            ReadOnlySpan<char> afterDie = name[DiePrefix.Length..];
            ReadOnlySpan<char> afterId  = afterDie.TrimStart(Digits);

            if (afterId.Length == afterDie.Length || !afterId.StartsWith('_')) {
                return null;
            }

            name = afterId[1..];
            rank++;
        }

        if (!name.StartsWith(block, StringComparison.Ordinal)) {
            return null;
        }

        name = name[block.Length..];

        ReadOnlySpan<char> afterIndex = name.TrimStart(Digits);

        if (afterIndex.Length < name.Length) {
            name = afterIndex;
            rank++;
        }

        if (name.StartsWith('_')) {
            ReadOnlySpan<char> part      = name[1..];
            ReadOnlySpan<char> afterPart = part.TrimStart(Digits);

            if (afterPart.Length == part.Length) {
                return null;
            }

            name = afterPart;
            rank++;
        }

        return name.IsEmpty ? rank : null;
    }

    public static List<IOReportChannelSample> Select(IReadOnlyList<IOReportChannelSample> deltas, string block)
    {
        List<(IOReportChannelSample Delta, int Rank)> ranked = [];

        foreach (IOReportChannelSample delta in deltas) {
            if (Rank(delta.Name, block) is { } rank) {
                ranked.Add((delta, rank));
            }
        }

        if (ranked.Count == 0) {
            return [];
        }

        int least = ranked.Min(entry => entry.Rank);

        return ranked
            .Where(entry => entry.Rank == least)
            .Select(entry => entry.Delta)
            .ToList();
    }
}
#endif
