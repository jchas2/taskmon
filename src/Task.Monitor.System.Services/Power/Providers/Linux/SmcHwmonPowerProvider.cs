#if __LINUX__
using System.Runtime.InteropServices;
using Task.Monitor.System.Services.Common;
using Task.Monitor.System.Services.Gpu;
using Task.Monitor.System.Services.Thermal.Providers.Linux;

namespace Task.Monitor.System.Services.Power.Providers.Linux;

// Running Linux on Mac hardware: Mac's SMC power keys through the macsmc_hwmon driver. Asahi Linux wrote the driver
// for Apple silicon, where the device tree lists the sensors. The t2linux kernel also runs it on Intel Macs,
// through macsmc_acpi on the SMC's ACPI device (APP0001), with a table of Intel keys built in whose
// labels end with the key, as in "System Total, 1 s Delayed (PSTR)". There the SMC measures the
// system, the CPU package and its cores, the GPUs and memory, and unlike RAPL needs no root. A
// stock kernel drives an Intel Mac's SMC with applesmc instead, which reports no power.
//
// TODO: Linux - Apple silicon is untested: its device tree's labels may not end with the key.
internal sealed class SmcHwmonPowerProvider(IReadOnlyList<HwmonChip> chips, Func<IReadOnlyList<GpuDevice>> getGpus)
    : IReadingProvider<PowerReading>
{
    private const double MicrosPerUnit = 1_000_000.0;

    // Apple silicon names its keys differently; the system total keeps its name.
    private static readonly (PowerComponent Component, string Rail, bool DiscreteGpu, string[] Keys)[] appleSiliconRails = [
        (PowerComponent.System, PowerRails.System, false, ["PSTR"]),
    ];

    private static readonly (PowerComponent Component, string Rail, bool DiscreteGpu, string[] Keys)[] intelRails = [
        (PowerComponent.System, PowerRails.System, false, ["PSTR"]),
        (PowerComponent.Cpu,    PowerRails.Cpu,    false, ["PCPT", "PCPR", "PCTR"]),
        (PowerComponent.Cpu,    PowerRails.Cores,  false, ["PCPC"]),
        (PowerComponent.Gpu,    PowerRails.Gpu,    false, ["PCPG"]),                    // Integrated GPUs.
        (PowerComponent.Gpu,    PowerRails.Gpu,    true,  ["PGTR", "PG0R"]),            // Discrete GPUs.
        (PowerComponent.Memory, PowerRails.Dram,   false, ["PM0R", "PM0C", "PMTR"]),
    ];

    private readonly List<(PowerComponent Component, string Rail, bool DiscreteGpu, string InputPath)> rails = [];

    private byte[] buffer = new byte[32];

    public string Diagnostic { get; private set; } = string.Empty;

    internal static string DiscreteGpuId(IReadOnlyList<GpuDevice> gpus) =>
        gpus.FirstOrDefault(gpu => gpu.AdapterType == GpuDeviceParser.DiscreteAdapterType)?.AdapterLuid.ToString() ?? string.Empty;

    public string Name => "SMC";

    public IEnumerable<PowerReading> Read()
    {
        IReadOnlyList<GpuDevice> gpus = getGpus();

        string integratedId = RaplPowerProvider.IntegratedGpuId(gpus);
        string discreteId   = DiscreteGpuId(gpus);

        foreach ((PowerComponent component, string rail, bool discreteGpu, string inputPath) in rails) {
            // Without a discrete GPU to show it with, its rail would merge with the integrated one's.
            if (discreteGpu && discreteId.Length == 0) {
                continue;
            }
 
            if (ProcFs.ReadNumber(inputPath, ref buffer) is { } microwatts && microwatts >= 0) {
                yield return new PowerReading {
                    Component   = component,
                    ComponentId = component != PowerComponent.Gpu ? string.Empty : discreteGpu ? discreteId : integratedId,
                    Rail        = rail,
                    Watts       = microwatts / MicrosPerUnit,
                    Source      = PowerSource.Smc
                };
            }
        }
    }

    // The key, and its input's path and value in µW, of each power input with a key in its label.
    internal static Dictionary<string, (string InputPath, long Microwatts)> ReadKeys(HwmonChip chip, ref byte[] buffer)
    {
        Dictionary<string, (string InputPath, long Microwatts)> keys = new(StringComparer.Ordinal);

        foreach (HwmonPower input in chip.Power.Where(input => !input.IsEnergy)) {
            if (SmcHwmonThermalProvider.TryGetKey(input.Label, out string key)) {
                keys[key] = (input.InputPath, ProcFs.ReadNumber(input.InputPath, ref buffer) ?? 0);
            }
        }

        return keys;
    }

    // Each rail takes its first key that reads above 0; one that reads 0 now, as a sleeping discrete
    // GPU's do, is tried again at the next probe.
    internal static List<(PowerComponent Component, string Rail, bool DiscreteGpu, string InputPath)> SelectRails(
        IReadOnlyDictionary<string, (string InputPath, long Microwatts)>  keys,
        bool                                                              appleSilicon)
    {
        List<(PowerComponent Component, string Rail, bool DiscreteGpu, string InputPath)> selected = [];

        foreach ((PowerComponent component, string rail, bool discreteGpu, string[] candidates) in appleSilicon ? appleSiliconRails : intelRails) {
            foreach (string key in candidates) {
                if (keys.TryGetValue(key, out (string InputPath, long Microwatts) input) && input.Microwatts > 0) {
                    selected.Add((component, rail, discreteGpu, input.InputPath));
                    break;
                }
            }
        }

        return selected;
    }

    public bool TryInitialise()
    {
        if (chips.FirstOrDefault(chip => chip.Name == SmcHwmonThermalProvider.ChipName) is not { } smc) {
            Diagnostic = $"NOT FOUND, no {SmcHwmonThermalProvider.ChipName} chip";
            return false;
        }

        Dictionary<string, (string InputPath, long Microwatts)> keys = ReadKeys(smc, ref buffer);

        rails.AddRange(SelectRails(keys, RuntimeInformation.OSArchitecture == Architecture.Arm64));

        if (rails.Count == 0) {
            Diagnostic = $"NOT FOUND, {SmcHwmonThermalProvider.ChipName} has none of the power keys this build knows";
            return false;
        }

        Diagnostic = $"OK, {rails.Count} rails from {keys.Count} keys";
        return true;
    }
}
#endif
