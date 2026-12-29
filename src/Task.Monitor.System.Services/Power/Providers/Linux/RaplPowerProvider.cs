#if __LINUX__
using System.Buffers.Text;
using System.Diagnostics;
using Task.Monitor.System.Services.Common;
using Task.Monitor.System.Services.Gpu;

namespace Task.Monitor.System.Services.Power.Providers.Linux;

internal sealed record RaplZone(
    PowerComponent Component,
    string         Rail,
    string         EnergyPath,
    long           MaxRange);

// The CPU's RAPL energy counters in /sys/class/powercap.
internal sealed class RaplPowerProvider(
    EnergyMeter                    meter,
    Func<IReadOnlyList<GpuDevice>> getGpus,
    string                         root = RaplPowerProvider.SysClassPowercap)
    : IReadingProvider<PowerReading>
{
    public const string SysClassPowercap = "/sys/class/powercap";

    private const int EACCES = 13;

    private readonly List<(PowerComponent Component, string Rail, List<RaplZone> Zones)> rails = [];

    private byte[] buffer = new byte[32];

    internal static (PowerComponent Component, string Rail)? Classify(string name) =>
        name switch {
            _ when name.StartsWith("package-", StringComparison.Ordinal) => (PowerComponent.Cpu, PowerRails.Cpu),
            "core"                                                       => (PowerComponent.Cpu, PowerRails.Cores),
            "uncore"                                                     => (PowerComponent.Gpu, PowerRails.Gpu),
            "dram"                                                       => (PowerComponent.Memory, PowerRails.Dram),
            "psys"                                                       => (PowerComponent.System, PowerRails.System),
                                                                       _ => null
        };

    public string Diagnostic { get; private set; } = string.Empty;

    // The uncore zone, and an Intel Mac's PCPG key, measure the Intel GPU on the CPU, which GpuService
    // types as Integrated. With none listed, as on a MacBook Pro whose firmware hides it, the reading
    // goes with no GPU rather than with the discrete one.
    internal static string IntegratedGpuId(IReadOnlyList<GpuDevice> gpus) =>
        gpus.FirstOrDefault(gpu => gpu.AdapterType == GpuDeviceParser.IntegratedAdapterType)?.AdapterLuid.ToString() ?? string.Empty;

    internal static List<RaplZone> ListZones(string root)
    {
        List<RaplZone> found = [];

        foreach (string entry in SysFs.ListEntries(root).Order(StringComparer.Ordinal)) {
            if (Path.GetFileName(entry).StartsWith("intel-rapl:", StringComparison.Ordinal) &&
                SysFs.ReadText(Path.Combine(entry, "name")) is { } name &&
                Classify(name) is { } rail) {

                found.Add(new RaplZone(
                    rail.Component,
                    rail.Rail,
                    Path.Combine(entry, "energy_uj"),
                    Math.Max(0, SysFs.ReadLong(Path.Combine(entry, "max_energy_range_uj")) ?? 0)));
            }
        }

        return found;
    }

    public string Name => "RAPL";

    public IEnumerable<PowerReading> Read()
    {
        long   timestamp = Stopwatch.GetTimestamp();
        string gpuId     = IntegratedGpuId(getGpus());

        foreach ((PowerComponent component, string rail, List<RaplZone> railZones) in rails) {
            double total    = 0;
            bool   complete = true;

            foreach (RaplZone zone in railZones) {
                if (ProcFs.ReadNumber(zone.EnergyPath, ref buffer) is { } microjoules &&
                    meter.Watts(
                        zone.EnergyPath,
                        microjoules,
                        zone.MaxRange,
                        timestamp) is { } watts) {

                    total += watts;
                }
                else {
                    complete = false;
                }
            }

            if (complete) {
                yield return new PowerReading {
                    Component   = component,
                    ComponentId = component == PowerComponent.Gpu ? gpuId : string.Empty,
                    Rail        = rail,
                    Watts       = total,
                    Source      = PowerSource.Rapl
                };
            }
        }
    }

    public bool TryInitialise()
    {
        List<RaplZone> found = ListZones(root);

        if (found.Count == 0) {
            Diagnostic = $"NOT FOUND, {root} has no intel-rapl zones";
            return false;
        }

        // Reading each counter once also seeds the meter, so the next cycle has a rate.
        long           timestamp = Stopwatch.GetTimestamp();
        List<RaplZone> readable  = [];

        foreach (RaplZone zone in found) {
            int length = ProcFs.Read(zone.EnergyPath, ref buffer, out int error);

            if (length <= 0 && error == EACCES) {
                Diagnostic = "NOT AVAILABLE, the energy counters can only be read as root since kernel 5.10";
                return false;
            }

            if (length > 0 && Utf8Parser.TryParse(buffer.AsSpan(0, length), out long microjoules, out _)) {
                meter.Seed(zone.EnergyPath, microjoules, timestamp);
                readable.Add(zone);
            }
        }

        if (readable.Count == 0) {
            Diagnostic = $"NOT FOUND, none of {found.Count} energy counters could be read";
            return false;
        }

        foreach (IGrouping<(PowerComponent Component, string Rail), RaplZone> rail in readable.GroupBy(zone => (zone.Component, zone.Rail))) {
            rails.Add((rail.Key.Component, rail.Key.Rail, [.. rail]));
        }

        return true;
    }
}
#endif
