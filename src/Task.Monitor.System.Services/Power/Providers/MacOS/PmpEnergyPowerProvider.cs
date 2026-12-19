#if __APPLE__
using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.Power.Providers.MacOS;

internal sealed class PmpEnergyPowerProvider(IOReportSampler sampler) : IReadingProvider<PowerReading>
{
    internal static readonly (string Group, string? SubGroup)[] Groups = [
        ("PMP",  "Energy Counters"),
        ("PMP0", "Energy Counters"),
        ("PMP1", "Energy Counters"),
    ];

    public string Diagnostic => sampler.Diagnostic;

    public string Name => "PMP Energy Counters";

    public IEnumerable<PowerReading> Read() =>
        sampler.Sample(out double seconds) is { } deltas ? ToReadings(deltas, seconds) : [];

    internal static List<PowerReading> ToReadings(IReadOnlyList<IOReportChannelSample> deltas, double seconds)
    {
        List<PowerReading> readings = [];

        if (seconds <= 0) {
            return readings;
        }

        Dictionary<(PowerComponent, string), double> joules = new();

        EnergyChannelFamily.AddBlocks(deltas, joules);

        foreach (((PowerComponent component, string rail), double energy) in joules) {
            readings.Add(new PowerReading {
                Component = component,
                Rail      = rail,
                Watts     = Math.Max(0, energy / seconds),
                Source    = PowerSource.PmpEnergy
            });
        }

        return readings;
    }

    public bool TryInitialise() => sampler.EnsureSubscribed();
}
#endif
