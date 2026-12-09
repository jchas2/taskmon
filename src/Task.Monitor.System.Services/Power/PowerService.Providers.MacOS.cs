#if __APPLE__
using Task.Monitor.System.Services.Common;
using Task.Monitor.System.Services.Gpu;
using Task.Monitor.System.Services.Power.Providers.MacOS;

namespace Task.Monitor.System.Services.Power;

public partial class PowerService
{
    private readonly IOReportSampler energySampler = new(nameof(PowerService), ("Energy Model", null));
    private readonly IOReportSampler pmpSampler    = new(nameof(PowerService), PmpEnergyPowerProvider.Groups);

    private readonly IOReportSampler clpcSampler = new(
        nameof(PowerService),
        [],
        channelFilter: null,
        extraChannels: () => ClpcDriver.Current?.CreateChannels() ?? nint.Zero);

    private readonly PowerReadingArbiter arbiter = new(
        nameof(PowerService),
        [PowerSource.Clpc, PowerSource.IOReport, PowerSource.PmpEnergy, PowerSource.Smc, PowerSource.SmartBattery]);

    private IReadingProvider<PowerReading>[]? energyProviders;

    private partial IEnumerable<IReadingProvider<PowerReading>> CreateProviders()
    {
        IReadOnlyList<GpuDevice> Gpus() => GetLatest<GpuInfo>()?.Specs.Devices ?? [];

        // These keep their sampler and counter state across re-probes.
        energyProviders ??= [
            new ClpcEnergyPowerProvider(clpcSampler, ClpcDriver.Current),
            new IOReportEnergyPowerProvider(energySampler, Gpus),
            new PmpEnergyPowerProvider(pmpSampler),
        ];

        return [
            .. energyProviders,
            new SmartBatteryPowerProvider(),
            new SmcPowerProvider(),
        ];
    }

    partial void OnStopPlatform()
    {
        energySampler.Dispose();
        pmpSampler.Dispose();
        clpcSampler.Dispose();
        energyProviders = null;
    }

    private partial List<PowerReading> SelectReadings(List<PowerReading> readings) => arbiter.Select(readings);
}
#endif
