#if __APPLE__
using System.Diagnostics;
using Task.Monitor.Interop.Mach;
using Task.Monitor.System.Native;
using Task.Monitor.System.Services.Common;
using Task.Monitor.System.Services.Npu;

namespace Task.Monitor.System.Services.Soc;

public sealed class SocService : WorkerService
{
    internal const string NeuralEngineDriver = "H11ANEIn";

    private const string GpuStatsGroup       = "GPU Stats";
    private const string NeuralEngineDetails = "DeviceProperties";
    private const string NeuralEngineGroup   = "ANE";
    private const string PowerManagerService = "pmgr";

    private static readonly string[] GpuFrequencyKeys = ["voltage-states9-sram", "voltage-states9"];

    private readonly IOReportSampler sampler = new(
        nameof(SocService),
        [
            (GpuStatsGroup,     "GPU Performance States"),
            (GpuStatsGroup,     "CLTM-induced GPU Performance States"),
            (GpuStatsGroup,     "GPU Power Controller States"),
            (NeuralEngineGroup, "IOP State"),
            ("SoC Stats",       "Cluster Power States"),
            ("PMP",             "SOC Floor"),
            ("PMP",             "DCS Floor"),
            ("PMP0",            "SOC Floor"),
            ("PMP0",            "DCS Floor"),
            ("PMP1",            "SOC Floor"),
            ("PMP1",            "DCS Floor"),
        ],
        channelFilter: (group, _, name) =>
            group is GpuStatsGroup or NeuralEngineGroup || name.Contains(NeuralEngineGroup, StringComparison.Ordinal),
        extraChannels: null);

    private IReadOnlyList<double>     gpuFrequencies = [];
    private NpuDevice?                neuralEngine;
    private PowerStateActivitySource? powerState;
    private NeuralEngineActivity?     activity;

    internal static NpuInfo BuildNpuInfo(NpuDevice device, NeuralEngineActivitySample? activity)
    {
        NpuInfo info = new();
        info.Specs.Devices.Add(device);

        if (activity is { } sample) {
            info.Metrics.Devices.Add(new NpuDeviceMetrics {
                Index       = device.Index,
                ActiveRatio = sample.Ratio,
                Kind        = sample.Kind,
                Source      = sample.Source
            });
        }

        return info;
    }

    protected override void OnDoWork(CancellationToken cancellationToken)
    {
        bool subscribed = sampler.EnsureSubscribed();

        if (IsFirstCycle) {
            Trace.WriteLine($"{ServiceName}: IOReport GPU and ANE channels {sampler.Diagnostic}");
        }

        if (!subscribed || sampler.Sample() is not { } channels) {
            return;
        }

        Publish(new SocInfo { Metrics = SocMetricsCalculator.Calculate(channels, gpuFrequencies) });

        if (neuralEngine is not null && activity is not null) {
            Publish(BuildNpuInfo(neuralEngine, activity.Sample(channels)));
        }
    }

    protected override void OnStart()
    {
        gpuFrequencies = ReadGpuFrequencies();
        neuralEngine   = ReadNeuralEngine();

        if (neuralEngine is not null) {
            powerState = new PowerStateActivitySource();

            activity = new NeuralEngineActivity(
                ServiceName,
                [new IopStateActivitySource(), new ClusterPowerStateActivitySource(), new PmpFloorActivitySource(), powerState]);
        }

        Trace.WriteLine(gpuFrequencies.Count > 0
            ? $"{ServiceName}: GPU frequency table OK, {gpuFrequencies.Count} states"
            : $"{ServiceName}: GPU frequency table NOT FOUND in {PowerManagerService}");

        Trace.WriteLine(neuralEngine is { } engine
            ? $"{ServiceName}: Neural Engine OK, {engine.Description}, {engine.Cores} cores"
            : $"{ServiceName}: Neural Engine NOT FOUND, no {NeuralEngineDriver}");
    }

    protected override void OnStop()
    {
        powerState?.Dispose();
        sampler.Dispose();
    }

    private static IReadOnlyList<double> ReadGpuFrequencies()
    {
        using IOObjectScope pmgr = new(IOKit.IOServiceGetMatchingService(0, IOKit.IOServiceNameMatching(PowerManagerService)));

        if (pmgr.IsNull) {
            return [];
        }

        foreach (string key in GpuFrequencyKeys) {
            if (IOKitProperties.SearchProperty(pmgr, key) is byte[] data) {
                return SocMetricsCalculator.ParseFrequencyTable(data);
            }
        }

        return [];
    }

    private static NpuDevice? ReadNeuralEngine()
    {
        using IOObjectScope driver = new(IOKit.IOServiceGetMatchingService(0, IOKit.IOServiceMatching(NeuralEngineDriver)));

        if (driver.IsNull) {
            return null;
        }

        return IOKitProperties.SearchProperty(driver, NeuralEngineDetails) is Dictionary<string, object?> properties
            ? NeuralEngineParser.Parse(properties)
            : null;
    }
}
#endif
