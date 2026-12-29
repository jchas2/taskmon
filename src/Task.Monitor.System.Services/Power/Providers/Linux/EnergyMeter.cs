#if __LINUX__
using System.Diagnostics;

namespace Task.Monitor.System.Services.Power.Providers.Linux;

// Turns energy counters into watts.
internal sealed class EnergyMeter
{
    private const double MicrosPerUnit  = 1_000_000.0;
    private const double MinimumSeconds = 0.25;

    private readonly Dictionary<string, (long Microjoules, long Timestamp)> samples = new(StringComparer.Ordinal);

    public void Clear() => samples.Clear();

    public void Forget(string counter) => samples.Remove(counter);

    public void Seed(string counter, long microjoules, long timestamp) =>
        samples.TryAdd(counter, (microjoules, timestamp));

    public double? Watts(
        string counter,
        long   microjoules,
        long   maxRange,
        long   timestamp)
    {
        if (!samples.TryGetValue(counter, out (long Microjoules, long Timestamp) last)) {
            samples[counter] = (microjoules, timestamp);
            return null;
        }

        double seconds = Stopwatch.GetElapsedTime(last.Timestamp, timestamp).TotalSeconds;

        if (seconds < MinimumSeconds) {
            return null;
        }

        samples[counter] = (microjoules, timestamp);

        long used = microjoules >= last.Microjoules 
            ? microjoules - last.Microjoules 
            : microjoules + maxRange - last.Microjoules;

        // A counter that went back without wrapping was reset; the next read has a fresh start.
        return used >= 0 && (maxRange > 0 || microjoules >= last.Microjoules) 
            ? used / MicrosPerUnit / seconds 
            : null;
    }
}
#endif
