#if __LINUX__
using System.Buffers.Text;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Task.Monitor.Interop.Unix;
using Task.Monitor.System.Services.Common;
using Task.Monitor.System.Services.Process;

namespace Task.Monitor.System.Services.Gpu;

// An engine's counters from fdinfo: busy nanoseconds, busy GPU cycles, and the GPU's total cycles
// for drivers that count cycles against it (xe). Capacity is how many engines of the class it covers.
internal readonly record struct DrmEngineCounter(
    long Nanoseconds,
    long Cycles,
    long TotalCycles,
    int  Capacity);

// What an open render or card node reports in /proc/<pid>/fdinfo/<fd>, as drm-usage-stats.rst
// describes. Device is drm-pdev, the GPU's PCI address or platform device name.
internal sealed class DrmFdInfo
{
    public long                                 ClientId       { get; set; } = -1;
    public long                                 DedicatedBytes { get; set; }
    public string                               Device         { get; set; } = string.Empty;
    public Dictionary<string, DrmEngineCounter> Engines        { get; } = new(StringComparer.Ordinal);
    public long                                 SharedBytes    { get; set; }
}

public partial class GpuService
{
    private const int    DrmRescanCycles      = 10;
    private const int    DrmStartupCycles     = 5;
    private const int    LinkTargetBytes      = 64;
    private const double NanosecondsPerSecond = 1_000_000_000.0;

    private readonly Dictionary<(string Device, long ClientId), DrmClient> drmClients   = new();
    private readonly Dictionary<int, DrmProcess>                           drmProcesses = new();

    // This cycle's sums of each engine's share of the time, per GPU and per process, and of the
    // memory each GPU's clients hold.
    private readonly Dictionary<(string Device, string Engine), double> deviceEngineLoad  = new();
    private readonly Dictionary<string, (long Dedicated, long Shared)>  deviceMemory      = new(StringComparer.Ordinal);
    private readonly Dictionary<(int Pid, string Engine), double>       processEngineLoad = new();

    // Each GPU's busiest engine this cycle, by device name.
    private readonly Dictionary<string, double> deviceBusy = new(StringComparer.Ordinal);

    // The clients found in the process being rescanned.
    private readonly HashSet<(string Device, long ClientId)> rescanClients = new();

    private byte[] fdInfoBuffer = new byte[4096];
    private int    drmCycle;

    private enum EngineField
    {
        Capacity,
        Cycles,
        Nanoseconds,
        TotalCycles
    }

    private sealed class DrmClient
    {
        public Dictionary<string, DrmEngineCounter> Engines    { get; set; } = new(StringComparer.Ordinal);
        public int                                  Generation { get; set; }
        public long                                 Timestamp  { get; set; }
    }

    private sealed class DrmProcess
    {
        public string[] FdInfoPaths { get; set; } = [];
        public int      FirstSeen   { get; init; }
        public int      Generation  { get; set; }
        public int      RescanAt    { get; set; }
    }

    // VRAM, an Intel card's local memory and the memory firmware set aside are the GPU's own; system
    // memory and AMD's GTT are shared with the CPU.
    private static void AddRegion(
        ReadOnlySpan<byte> region,
        long               bytes,
        ref long           dedicated,
        ref long           shared)
    {
        if (region.StartsWith("vram"u8) || region.StartsWith("local"u8) || region.StartsWith("stolen"u8)) {
            dedicated += bytes;
        }
        else if (region.StartsWith("system"u8) || region.StartsWith("gtt"u8)) {
            shared += bytes;
        }
    }

    private void ApplyDrmClient(int pid, DrmFdInfo info, long now)
    {
        (string Device, long ClientId) key = (info.Device, info.ClientId);

        // A client's fd can be open more than once, in one process or several.
        if (drmClients.TryGetValue(key, out DrmClient? client) && client.Generation == drmCycle) {
            return;
        }

        (long dedicated, long shared) = deviceMemory.GetValueOrDefault(info.Device);
        deviceMemory[info.Device]     = (dedicated + info.DedicatedBytes, shared + info.SharedBytes);

        if (client == null) {
            drmClients[key] = new DrmClient {
                Engines    = info.Engines,
                Generation = drmCycle,
                Timestamp  = now
            };

            return;
        }

        double elapsedNanoseconds = Stopwatch.GetElapsedTime(client.Timestamp, now).TotalSeconds * NanosecondsPerSecond;

        foreach ((string engine, DrmEngineCounter counter) in info.Engines) {
            if (!client.Engines.TryGetValue(engine, out DrmEngineCounter previous)) {
                continue;
            }

            double fraction = EngineFraction(previous, counter, elapsedNanoseconds);

            CollectionsMarshal.GetValueRefOrAddDefault(deviceEngineLoad, (info.Device, engine), out _)  += fraction;
            CollectionsMarshal.GetValueRefOrAddDefault(processEngineLoad, (pid, engine), out _)         += fraction;
        }

        client.Engines    = info.Engines;
        client.Generation = drmCycle;
        client.Timestamp  = now;
    }

    // The engine's busy share since the previous sample, from 0 to 1 across all the engines its
    // counter covers. Busy cycles only measure against the GPU's total cycles: panfrost and msm
    // report cycles without them, next to busy time.
    internal static double EngineFraction(DrmEngineCounter previous, DrmEngineCounter current, double elapsedNanoseconds)
    {
        bool   byCycles = current.TotalCycles > 0 && previous.TotalCycles > 0;
        double busy     = byCycles ? current.Cycles - previous.Cycles : current.Nanoseconds - previous.Nanoseconds;
        double span     = byCycles ? current.TotalCycles - previous.TotalCycles : elapsedNanoseconds;

        return busy > 0 && span > 0
            ? Math.Clamp(busy / span / Math.Max(1, current.Capacity), 0.0, 1.0)
            : 0.0;
    }

    // The fdinfo paths of a process's open DRM nodes. Only the owner, or root, can list another
    // process's fds. Directory.Enumerate* would stat each fd's target, which costs more than the
    // readlink, and a process holds thousands.
    internal static unsafe string[] FindDrmFds(int pid)
    {
        nint dir = Sys.OpenDir($"/proc/{pid}/fd");

        if (dir == nint.Zero) {
            return [];
        }

        List<string>? found = null;

        try {
            Sys.DirectoryEntry entry = default;

            while (Sys.ReadDir(dir, &entry) == 0) {
                ReadOnlySpan<byte> name = entry.NameLength >= 0
                    ? new ReadOnlySpan<byte>(entry.Name, entry.NameLength)
                    : MemoryMarshal.CreateReadOnlySpanFromNullTerminated(entry.Name);

                if (Utf8Parser.TryParse(name, out int fd, out int consumed) &&
                    consumed == name.Length &&
                    IsDrmNode($"/proc/{pid}/fd/{fd}")) {

                    (found ??= []).Add($"/proc/{pid}/fdinfo/{fd}");
                }
            }
        }
        finally {
            Sys.CloseDir(dir);
        }

        return found?.ToArray() ?? [];
    }

    private static unsafe bool IsDrmNode(string fdPath)
    {
        byte* target = stackalloc byte[LinkTargetBytes];
        int   length = Sys.ReadLink(fdPath, target, LinkTargetBytes);

        return length > 0 && new ReadOnlySpan<byte>(target, length).StartsWith("/dev/dri/"u8);
    }

    private static long MemoryUnit(ReadOnlySpan<byte> unit) =>
        unit switch {
            _ when unit.SequenceEqual("KiB"u8) => 1L << 10,
            _ when unit.SequenceEqual("MiB"u8) => 1L << 20,
            _ when unit.SequenceEqual("GiB"u8) => 1L << 30,
                                             _ => 1
        };

    // Null when the fd isn't a DRM node, or the driver doesn't report usage.
    internal static DrmFdInfo? ParseFdInfo(ReadOnlySpan<byte> text)
    {
        DrmFdInfo info  = new();
        bool      isDrm = false;

        // drm-memory-<region> is the older name for drm-resident-<region>.
        long residentDedicated = 0;
        long residentShared    = 0;
        long olderDedicated    = 0;
        long olderShared       = 0;
        bool sawResident       = false;

        foreach (Range range in text.Split((byte)'\n')) {
            ReadOnlySpan<byte> line  = text[range];
            int                colon = line.IndexOf((byte)':');

            if (colon <= 0) {
                continue;
            }

            ReadOnlySpan<byte> key   = line[..colon];
            ReadOnlySpan<byte> value = line[(colon + 1)..].Trim(" \t"u8);

            if (key.SequenceEqual("drm-driver"u8)) {
                isDrm = true;
                continue;
            }

            if (key.SequenceEqual("drm-pdev"u8)) {
                info.Device = Encoding.ASCII.GetString(value);
                continue;
            }

            if (!Utf8Parser.TryParse(value, out long number, out int consumed)) {
                continue;
            }

            long bytes = number * MemoryUnit(value[consumed..].Trim((byte)' '));

            if (key.SequenceEqual("drm-client-id"u8)) {
                info.ClientId = number;
            }
            else if (key.StartsWith("drm-engine-capacity-"u8)) {
                UpdateEngine(
                    info,
                    key["drm-engine-capacity-"u8.Length..],
                    EngineField.Capacity,
                    number);
            }
            else if (key.StartsWith("drm-engine-"u8)) {
                UpdateEngine(
                    info,
                    key["drm-engine-"u8.Length..],
                    EngineField.Nanoseconds,
                    number);
            }
            else if (key.StartsWith("drm-total-cycles-"u8)) {
                UpdateEngine(
                    info,
                    key["drm-total-cycles-"u8.Length..],
                    EngineField.TotalCycles,
                    number);
            }
            else if (key.StartsWith("drm-cycles-"u8)) {
                UpdateEngine(
                    info,
                    key["drm-cycles-"u8.Length..],
                    EngineField.Cycles,
                    number);
            }
            else if (key.StartsWith("drm-resident-"u8)) {
                sawResident = true;

                AddRegion(
                    key["drm-resident-"u8.Length..],
                    bytes,
                    ref residentDedicated,
                    ref residentShared);
            }
            else if (key.StartsWith("drm-memory-"u8)) {
                AddRegion(
                    key["drm-memory-"u8.Length..],
                    bytes,
                    ref olderDedicated,
                    ref olderShared);
            }
        }

        info.DedicatedBytes = sawResident ? residentDedicated : olderDedicated;
        info.SharedBytes    = sawResident ? residentShared : olderShared;

        return isDrm && info.ClientId >= 0 && info.Device.Length > 0 ? info : null;
    }

    // A process opens the GPU some way into its start-up, so one that started after the first
    // cycle is looked at each cycle for a while; the rescans of the rest are spread over the cycles.
    private int RescanInterval(int pid, int firstSeen) =>
        firstSeen > 1 && drmCycle - firstSeen < DrmStartupCycles ? 1 : DrmRescanCycles + pid % DrmRescanCycles;

    private void ResetDrmClients()
    {
        drmClients.Clear();
        drmProcesses.Clear();
        deviceBusy.Clear();
        rescanClients.Clear();
        deviceEngineLoad.Clear();
        deviceMemory.Clear();
        processEngineLoad.Clear();

        drmCycle = 0;
    }

    // Reads every DRM client this user can see, into deviceBusy and deviceMemory, and adds each
    // process's busiest engine to processFractions.
    private void SampleDrmClients(IDictionary<int, double> processFractions)
    {
        long now = Stopwatch.GetTimestamp();

        drmCycle++;
        deviceBusy.Clear();
        deviceEngineLoad.Clear();
        deviceMemory.Clear();
        processEngineLoad.Clear();

        foreach (int pid in ProcessSampleReader.ListPids()) {
            if (!drmProcesses.TryGetValue(pid, out DrmProcess? process)) {
                drmProcesses[pid] = process = new DrmProcess { FirstSeen = drmCycle, RescanAt = drmCycle };
            }

            process.Generation = drmCycle;

            bool rescan = drmCycle >= process.RescanAt;

            if (rescan) {
                process.FdInfoPaths = FindDrmFds(pid);
                process.RescanAt    = drmCycle + RescanInterval(pid, process.FirstSeen);

                rescanClients.Clear();
            }

            string[] paths = process.FdInfoPaths;
            int      kept  = 0;

            for (int i = 0; i < paths.Length; i++) {
                int        length = ProcFs.Read(paths[i], ref fdInfoBuffer, out _);
                DrmFdInfo? info   = length > 0 ? ParseFdInfo(fdInfoBuffer.AsSpan(0, length)) : null;

                // The fd was closed, or reused for another file.
                if (info == null) {
                    process.RescanAt = drmCycle + 1;
                    continue;
                }

                // A process can hold one client on many fds (gnome-shell has dozens), and the kernel
                // walks all of a client's buffers to report its memory, so only the first is read again.
                if (rescan && !rescanClients.Add((info.Device, info.ClientId))) {
                    continue;
                }

                paths[kept++] = paths[i];
                ApplyDrmClient(pid, info, now);
            }

            if (kept < paths.Length) {
                process.FdInfoPaths = paths[..kept];
            }
        }

        foreach ((int pid, DrmProcess process) in drmProcesses) {
            if (process.Generation != drmCycle) {
                drmProcesses.Remove(pid);
            }
        }

        foreach (((string Device, long ClientId) key, DrmClient client) in drmClients) {
            if (client.Generation != drmCycle) {
                drmClients.Remove(key);
            }
        }

        foreach (((int pid, _), double load) in processEngineLoad) {
            if (load > 0.0) {
                processFractions[pid] = Math.Max(processFractions.TryGetValue(pid, out double seen) ? seen : 0.0, Math.Clamp(load, 0.0, 1.0));
            }
        }

        foreach (((string device, _), double load) in deviceEngineLoad) {
            deviceBusy[device] = Math.Max(deviceBusy.GetValueOrDefault(device), Math.Clamp(load, 0.0, 1.0));
        }
    }

    private static void UpdateEngine(
        DrmFdInfo          info,
        ReadOnlySpan<byte> engine,
        EngineField        field,
        long               number)
    {
        ref DrmEngineCounter counter = ref CollectionsMarshal.GetValueRefOrAddDefault(info.Engines, Encoding.ASCII.GetString(engine), out _);

        counter = field switch {
            EngineField.Capacity    => counter with { Capacity = (int)number },
            EngineField.Cycles      => counter with { Cycles = number },
            EngineField.Nanoseconds => counter with { Nanoseconds = number },
            EngineField.TotalCycles => counter with { TotalCycles = number },
                                  _ => counter
        };
    }
}
#endif
