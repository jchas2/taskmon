#if __LINUX__
using System.Diagnostics;
using Task.Monitor.System.Services.Common;
using Task.Monitor.System.Services.Disk;
using Task.Monitor.System.Services.Gpu;
using Task.Monitor.System.Services.Thermal.Providers.Linux;

namespace Task.Monitor.System.Services.Thermal;

public partial class ThermalService
{
    private readonly HwmonFanReader  fanReader       = new();
    private readonly ThrottleMonitor throttleMonitor = new();

    private partial IEnumerable<IReadingProvider<ThermalSensor>> CreateProviders()
    {
        IReadOnlyList<DiskDevice> Disks() => GetLatest<DiskInfo>()?.Specs.Devices ?? [];
        IReadOnlyList<GpuDevice> Gpus()   => GetLatest<GpuInfo>()?.Specs.Devices ?? [];

        // The chips are listed once per probe, for the providers and the fans.
        List<HwmonChip> chips = Hwmon.ListChips();
        fanReader.SetChips(chips);
        throttleMonitor.SetCounters(ThrottleMonitor.ListCounters(ThrottleMonitor.SysCpu));

        return [
            new HwmonThermalProvider(chips, Disks),
            new SmcHwmonThermalProvider(chips, Gpus),
            new ThermalZoneProvider(chips, Gpus),
            new NvmlThermalProvider(Gpus),
        ];
    }

    partial void OnStopPlatform()
    {
        fanReader.Reset();
        throttleMonitor.Reset();
    }

    partial void ReadPlatform(ThermalMetrics metrics)
    {
        metrics.Fans     = fanReader.Read();
        metrics.Pressure = throttleMonitor.Read(Stopwatch.GetTimestamp());

        if (IsFirstCycle) {
            Trace.WriteLine(throttleMonitor.Count > 0
                ? $"{ServiceName}: thermal_throttle OK, {throttleMonitor.Count} counters"
                : $"{ServiceName}: thermal_throttle NOT FOUND, no thermal pressure (only Intel CPUs count throttling)");
        }
    }
}
#endif
