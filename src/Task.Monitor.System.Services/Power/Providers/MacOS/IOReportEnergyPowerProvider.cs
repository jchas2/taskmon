#if __APPLE__
using System.Diagnostics;
using Task.Monitor.System.Services.Common;
using Task.Monitor.System.Services.Gpu;

namespace Task.Monitor.System.Services.Power.Providers.MacOS;

internal sealed class IOReportEnergyPowerProvider(
    IOReportSampler                sampler,
    Func<IReadOnlyList<GpuDevice>> getGpus) : IReadingProvider<PowerReading>
{
    private static readonly (PowerComponent Component, string Rail)[] ReadingOrder = [
        (PowerComponent.Cpu,          PowerRails.Cpu),
        (PowerComponent.Cpu,          PowerRails.EfficiencyCores),
        (PowerComponent.Cpu,          PowerRails.PerformanceCores),
        (PowerComponent.Gpu,          PowerRails.Gpu),
        (PowerComponent.NeuralEngine, PowerRails.NeuralEngine),
        (PowerComponent.Memory,       PowerRails.Dram),
        (PowerComponent.Display,      PowerRails.Display),
    ];

    private static readonly (PowerComponent, string) CpuTotal = (PowerComponent.Cpu, PowerRails.Cpu);
    private static readonly (PowerComponent, string) GpuTotal = (PowerComponent.Gpu, PowerRails.Gpu);

    private readonly EnergyModelHealth    health  = new();
    private readonly EnergyCounterTracker tracker = new();
    private readonly long                 started = Stopwatch.GetTimestamp();

    private EnergyModelState loggedState = EnergyModelState.Live;

    public string Diagnostic => sampler.Diagnostic;

    private static bool IsCluster(string channel, string prefix) =>
        channel.StartsWith(prefix, StringComparison.Ordinal) && channel.EndsWith("_CPU", StringComparison.Ordinal);

    internal static (PowerComponent Component, string Rail)? MapChannel(string channel) => channel switch {
        "CPU Energy"                      => (PowerComponent.Cpu,     PowerRails.Cpu),
        "ECPU"                            => (PowerComponent.Cpu,     PowerRails.EfficiencyCores),
        "PCPU"                            => (PowerComponent.Cpu,     PowerRails.PerformanceCores),
        "GPU Energy"                      => (PowerComponent.Gpu,     PowerRails.Gpu),
        "DISP" or "DISPEXT"               => (PowerComponent.Display, PowerRails.Display),
        _ when IsCluster(channel, "EACC") => (PowerComponent.Cpu,     PowerRails.EfficiencyCores),
        _ when IsCluster(channel, "PACC") => (PowerComponent.Cpu,     PowerRails.PerformanceCores),
                                        _ => null
    };

    public string Name => "IOReport";

    // The GPU counter belongs to the GPU driver and stays live when the others are frozen or batched.
    public IEnumerable<PowerReading> Read()
    {
        if (sampler.Sample(out double seconds) is not { } deltas || seconds <= 0) {
            return [];
        }

        Dictionary<(PowerComponent, string), double> joules = SumJoules(deltas);

        bool    cpuMoved  = joules.GetValueOrDefault(CpuTotal) != 0;
        double? gpuJoules = joules.Remove(GpuTotal, out double gpu) ? gpu : null;

        IReadOnlyDictionary<(PowerComponent, string), double> held = tracker.Add(joules, seconds, cpuMoved);

        EnergyModelState state = health.Update(
            Stopwatch.GetElapsedTime(started).TotalSeconds,
            cpuMoved,
            held.GetValueOrDefault(CpuTotal));

        if (state != loggedState) {
            Trace.WriteLine($"{nameof(PowerService)}: IOReport Energy Model counters {state}");
            loggedState = state;
        }

        Dictionary<(PowerComponent, string), double> watts = state == EnergyModelState.Frozen
            ? new()
            : new(held);

        if (gpuJoules is { } gpuEnergy) {
            watts[GpuTotal] = gpuEnergy / seconds;
        }

        string gpuId = getGpus().FirstOrDefault()?.AdapterLuid.ToString() ?? "0";

        return ToReadings(watts, gpuId);
    }

    internal static Dictionary<(PowerComponent, string), double> SumJoules(IReadOnlyList<IOReportChannelSample> deltas)
    {
        Dictionary<(PowerComponent, string), double> joules = new();

        foreach (IOReportChannelSample delta in deltas) {
            if (MapChannel(delta.Name) is { } key && ToJoules(delta.Value, delta.Unit) is { } energy) {
                joules[key] = joules.GetValueOrDefault(key) + energy;
            }
        }

        EnergyChannelFamily.AddBlocks(deltas, joules);

        if (!joules.ContainsKey(CpuTotal)) {
            double clusters = joules.Where(entry => entry.Key.Item1 == PowerComponent.Cpu).Sum(entry => entry.Value);

            if (clusters > 0) {
                joules[CpuTotal] = clusters;
            }
        }

        return joules;
    }

    internal static double? ToJoules(long value, string? unit) => unit switch {
        "J"          => value,
        "mJ"         => value * 1e-3,
        "uJ" or "µJ" => value * 1e-6,
        "nJ"         => value * 1e-9,
                   _ => null
    };

    internal static List<PowerReading> ToReadings(IReadOnlyList<IOReportChannelSample> deltas, double seconds, string gpuId)
    {
        if (seconds <= 0) {
            return [];
        }

        Dictionary<(PowerComponent, string), double> watts = SumJoules(deltas)
            .ToDictionary(entry => entry.Key, entry => entry.Value / seconds);

        return ToReadings(watts, gpuId);
    }

    internal static List<PowerReading> ToReadings(IReadOnlyDictionary<(PowerComponent, string), double> watts, string gpuId)
    {
        List<PowerReading> readings = new();

        foreach ((PowerComponent component, string rail) in ReadingOrder) {
            if (!watts.TryGetValue((component, rail), out double value)) {
                continue;
            }

            readings.Add(new PowerReading {
                Component   = component,
                ComponentId = component == PowerComponent.Gpu ? gpuId : string.Empty,
                Rail        = rail,
                Watts       = Math.Max(0, value),
                Source      = PowerSource.IOReport
            });
        }

        return readings;
    }

    public bool TryInitialise() => sampler.EnsureSubscribed();
}
#endif
