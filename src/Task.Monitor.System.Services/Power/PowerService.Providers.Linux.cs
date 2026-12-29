#if __LINUX__
using Task.Monitor.System.Services.Common;
using Task.Monitor.System.Services.Gpu;
using Task.Monitor.System.Services.Power.Providers.Linux;

namespace Task.Monitor.System.Services.Power;

public partial class PowerService
{
    // Where two providers measure the same rail: a GPU's own driver over the CPU's view of it,
    // and the SMC, which needs no root, over RAPL for the system and the CPU.
    private readonly PowerReadingArbiter arbiter = new(
        nameof(PowerService),
        [PowerSource.Nvml, 
         PowerSource.PowerMeter, 
         PowerSource.Smc, 
         PowerSource.Rapl, 
         PowerSource.Hwmon, 
         PowerSource.Battery]);

    private readonly EnergyMeter energyMeter = new();

    private partial IEnumerable<IReadingProvider<PowerReading>> CreateProviders()
    {
        IReadOnlyList<GpuDevice> Gpus() => GetLatest<GpuInfo>()?.Specs.Devices ?? [];

        List<HwmonChip> chips = Hwmon.ListChips();

        return [
            new NvmlPowerProvider(Gpus),
            new HwmonPowerProvider(chips, energyMeter),
            new SmcHwmonPowerProvider(chips, Gpus),
            new RaplPowerProvider(energyMeter, Gpus),
            new BatteryPowerProvider(),
        ];
    }

    partial void OnStopPlatform() => energyMeter.Clear();

    private partial List<PowerReading> SelectReadings(List<PowerReading> readings) => arbiter.Select(readings);
}
#endif
