#if __APPLE__
using System.Diagnostics;
using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.Soc;

internal sealed class NeuralEngineActivity(string owner, IReadOnlyList<INeuralEngineActivitySource> sources)
{
    private INeuralEngineActivitySource? active;
    private string?                      logged;

    public NeuralEngineActivitySample? Sample(IReadOnlyList<IOReportChannelSample> channels)
    {
        if (active?.Ratio(channels) is { } held) {
            return new NeuralEngineActivitySample(held, active.Kind, active.Name);
        }

        active = null;

        double       ratio   = 0;
        List<string> results = [];

        foreach (INeuralEngineActivitySource source in sources) {
            if (!source.IsPresent(channels)) {
                results.Add($"{source.Name} NOT FOUND");
            }
            else if (active is not null) {
                results.Add($"{source.Name} FOUND");
            }
            else if (source.Ratio(channels) is { } value) {
                active = source;
                ratio  = value;
                results.Add($"{source.Name} OK");
            }
            else {
                results.Add($"{source.Name} NO DATA");
            }
        }

        string text = active is null
            ? $"{owner}: Neural Engine activity NOT FOUND, {string.Join(", ", results)}"
            : $"{owner}: Neural Engine activity from {active.Name} ({active.Kind}), {string.Join(", ", results)}";

        if (text != logged) {
            Trace.WriteLine(text);
            logged = text;
        }

        return active is null ? null : new NeuralEngineActivitySample(ratio, active.Kind, active.Name);
    }
}
#endif
