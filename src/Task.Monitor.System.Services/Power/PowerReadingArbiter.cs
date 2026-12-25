using System.Diagnostics;

namespace Task.Monitor.System.Services.Power;

// Several providers can measure the same rail. Only the reading from the source earliest in the
// priority list is kept, in the position the rail first appeared.
internal sealed class PowerReadingArbiter(string owner, PowerSource[] priority)
{
    private readonly Dictionary<(PowerComponent, string, string), PowerSource> logged = new();

    private static string Describe(PowerReading reading) =>
        reading.ComponentId.Length > 0 
            ? $"{reading.Rail} {reading.ComponentId}" 
            : reading.Rail;

    private int Rank(PowerSource source)
    {
        int index = Array.IndexOf(priority, source);

        return index < 0 
            ? int.MaxValue 
            : index;
    }

    public List<PowerReading> Select(List<PowerReading> readings)
    {
        Dictionary<(PowerComponent, string, string), int> positions = new();
        List<PowerReading>                                selected  = [];

        foreach (PowerReading reading in readings) {
            (PowerComponent, string, string) key = (reading.Component, reading.Rail, reading.ComponentId);

            if (!positions.TryGetValue(key, out int position)) {
                positions[key] = selected.Count;
                selected.Add(reading);
            }
            else if (Rank(reading.Source) < Rank(selected[position].Source)) {
                selected[position] = reading;
            }
        }

        foreach (PowerReading reading in selected) {
            (PowerComponent, string, string) key = (reading.Component, reading.Rail, reading.ComponentId);

            if (logged.TryGetValue(key, out PowerSource source) && source == reading.Source) {
                continue;
            }

            logged[key] = reading.Source;
            Trace.WriteLine($"{owner}: {Describe(reading)} power from {reading.Source}");
        }

        return selected;
    }
}
