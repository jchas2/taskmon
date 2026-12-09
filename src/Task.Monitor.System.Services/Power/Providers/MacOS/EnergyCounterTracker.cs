#if __APPLE__
namespace Task.Monitor.System.Services.Power.Providers.MacOS;

// Counters that are published in batches read zero between batches and double on them. Energy is
// held until the reference counter moves and then spread over the whole span, and the last
// reading is repeated in between.
internal sealed class EnergyCounterTracker
{
    private readonly Dictionary<(PowerComponent, string), double> pending = new();

    private Dictionary<(PowerComponent, string), double> watts = new();
    private double                                       pendingSeconds;

    public IReadOnlyDictionary<(PowerComponent, string), double> Add(
        IReadOnlyDictionary<(PowerComponent, string), double> joules,
        double                                                seconds,
        bool                                                  published)
    {
        pendingSeconds += seconds;

        foreach (((PowerComponent, string) key, double value) in joules) {
            pending[key] = pending.GetValueOrDefault(key) + value;
        }

        if (published && pendingSeconds > 0) {
            watts = pending.ToDictionary(entry => entry.Key, entry => entry.Value / pendingSeconds);

            pending.Clear();
            pendingSeconds = 0;
        }

        return watts;
    }
}
#endif
