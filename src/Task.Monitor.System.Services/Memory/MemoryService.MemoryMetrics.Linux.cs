#if __LINUX__
using System.Buffers.Text;
using System.Diagnostics;
using Task.Monitor.Cli.Utils;
using Task.Monitor.System.Native;
using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.Memory;

public partial class MemoryService
{
    private const ulong  KilobyteBytes   = 1024;
    private const string MemInfoPath     = "/proc/meminfo";
    private const long   OvercommitNever = 2;
    private const string OvercommitPath  = "/proc/sys/vm/overcommit_memory";
    private const string PressurePath    = "/proc/pressure/memory";
    private const string VmStatPath      = "/proc/vmstat";

    // Memory pressure from PSI: the share of the last 10 seconds that tasks spent stalled waiting
    // for memory. "some" is at least one task, "full" every task at once, so a full stall is the
    // worse. Android's low memory killer starts near 7%.
    private const double PressureCriticalFullPercent = 10.0;
    private const double PressureWarningSomePercent  = 10.0;

    private byte[]     memoryBuffer = new byte[8192];
    private MemInfo    memInfo;
    private VmCounters previousCounters;
    private long       previousCountersTimestamp;

    // The /proc/meminfo lines taskmon uses, in bytes.
    internal readonly record struct MemInfo(
        ulong Total,
        ulong Free,
        ulong Available,
        ulong Buffers,
        ulong Cached,
        ulong Dirty,
        ulong Writeback,
        ulong Shmem,
        ulong SReclaimable,
        ulong SwapTotal,
        ulong SwapFree,
        ulong CommitLimit,
        ulong CommittedAs);

    internal readonly record struct MemoryBreakdown(
        ulong InUse,
        ulong Modified,
        ulong Standby,
        ulong Free);

    // The /proc/vmstat counts taskmon turns into rates: pages swapped in and out, and page faults,
    // of which the major ones waited on the disk.
    internal readonly record struct VmCounters(
        ulong SwapIns,
        ulong SwapOuts,
        ulong Faults,
        ulong MajorFaults);

    // Splits memory the way Windows' memory lists do. Modified is dirty file data not yet written
    // back, and standby is the clean cache the kernel can drop at once. Shared memory (tmpfs and
    // graphics buffers) sits in the cache figures but can't be dropped, so it counts as in use.
    internal static MemoryBreakdown Breakdown(MemInfo info)
    {
        ulong free     = Math.Min(info.Free, info.Total);
        ulong modified = Math.Min(info.Dirty + info.Writeback, info.Total - free);
        ulong cache    = info.Buffers + info.Cached + info.SReclaimable;
        ulong held     = info.Shmem + modified;
        ulong standby  = Math.Min(cache > held ? cache - held : 0, info.Total - free - modified);

        return new MemoryBreakdown(
            info.Total - free - modified - standby,
            modified,
            standby,
            free);
    }

    private static ulong Kilobytes(ReadOnlySpan<byte> text, ReadOnlySpan<byte> key) =>
        ProcFs.TryGetValue(
            text,
            key,
            0,
            out long kilobytes) && kilobytes > 0 ? (ulong)kilobytes * KilobyteBytes : 0;

    private void OnDoWorkMemoryCompressionMetrics(MemoryInfo memoryInfo)
    {
        if (memInfo.Total == 0) {
            return;
        }

        MemoryBreakdown breakdown = Breakdown(memInfo);
        double          total     = memInfo.Total;

        memoryInfo.Metrics.InUseBytes    = breakdown.InUse;
        memoryInfo.Metrics.ModifiedBytes = breakdown.Modified;
        memoryInfo.Metrics.StandbyBytes  = breakdown.Standby;
        memoryInfo.Metrics.FreeBytes     = breakdown.Free;

        memoryInfo.Metrics.InUseBytesRatio    = breakdown.InUse / total;
        memoryInfo.Metrics.ModifiedBytesRatio = breakdown.Modified / total;
        memoryInfo.Metrics.StandbyBytesRatio  = breakdown.Standby / total;
        memoryInfo.Metrics.FreeBytesRatio     = breakdown.Free / total;
    }

    private void OnDoWorkMemoryMetrics(MemoryInfo memoryInfo)
    {
        int  length = ProcFs.Read(MemInfoPath, ref memoryBuffer, out int error);
        bool read   = length > 0 && TryParseMemInfo(memoryBuffer.AsSpan(0, length), out memInfo);

        if (IsFirstCycle) {
            Trace.WriteLine(read
                ? $"{ServiceName}: {MemInfoPath} OK"
                : $"{ServiceName}: {MemInfoPath} FAILED {ErrorCodes.Describe(error)}");
        }

        if (!read) {
            memInfo = default;

            TraceEx.WriteLineOnce(
                $"{nameof(MemoryService)} {MemInfoPath}",
                $"{ServiceName}: {MemInfoPath} FAILED {ErrorCodes.Describe(error)}");

            return;
        }

        MemoryMetrics metrics = memoryInfo.Metrics;

        metrics.TotalPhysical     = memInfo.Total;
        metrics.AvailablePhysical = Math.Min(memInfo.Available, memInfo.Total);
        metrics.TotalPageFile     = memInfo.SwapTotal;
        metrics.AvailablePageFile = Math.Min(memInfo.SwapFree, memInfo.SwapTotal);
        metrics.TotalVirtual      = 0;
        metrics.AvailableVirtual  = 0;

        // The names say available, but each ratio is the share in use, as on Windows and macOS.
        metrics.AvailablePhysicalRatio = metrics.TotalPhysical > 0
            ? 1.0 - metrics.AvailablePhysical / (double)metrics.TotalPhysical
            : 0.0;

        metrics.AvailablePageFileRatio = metrics.TotalPageFile > 0
            ? 1.0 - metrics.AvailablePageFile / (double)metrics.TotalPageFile
            : 0.0;

        metrics.AvailableVirtualRatio = 0.0;

        // Linux enforces the commit limit only when overcommit is off. Otherwise programs commit
        // far more than the limit as a matter of course (often three times it), and a commit
        // percentage would report a crisis that isn't there.
        if (ReadOvercommitMode() == OvercommitNever) {
            metrics.CommitLimit = memInfo.CommitLimit;
            metrics.CommitTotal = memInfo.CommittedAs;
        }

        ReadPagingRates(metrics);
    }

    private void OnDoWorkPressureMetrics(MemoryInfo memoryInfo)
    {
        double some   = 0;
        double full   = 0;
        int    length = ProcFs.Read(PressurePath, ref memoryBuffer, out int error);
        bool   read   = length > 0 && TryParsePressure(memoryBuffer.AsSpan(0, length), out some, out full);

        // A kernel built without PSI, or booted with psi=0, has no file: the health rule then falls
        // back to available memory and hard faults, as on Windows.
        if (IsFirstCycle) {
            Trace.WriteLine(read
                ? $"{ServiceName}: {PressurePath} OK"
                : $"{ServiceName}: {PressurePath} FAILED {ErrorCodes.Describe(error)}, no memory pressure");
        }

        if (read) {
            memoryInfo.Metrics.Pressure = ToMemoryPressure(some, full);
        }
    }

    internal static double? RatePerSecond(
        ulong  previous,
        ulong  current,
        double seconds,
        double scale) =>
        seconds > 0 && current >= previous
            ? (current - previous) * scale / seconds
            : null;

    private long ReadOvercommitMode()
    {
        int length = ProcFs.Read(OvercommitPath, ref memoryBuffer, out _);

        return length > 0 && Utf8Parser.TryParse(memoryBuffer.AsSpan(0, length), out long mode, out _) ? mode : 0;
    }

    private void ReadPagingRates(MemoryMetrics metrics)
    {
        int length = ProcFs.Read(VmStatPath, ref memoryBuffer, out int error);

        if (IsFirstCycle && length <= 0) {
            Trace.WriteLine($"{ServiceName}: {VmStatPath} FAILED {ErrorCodes.Describe(error)}, no paging rates");
        }

        if (length <= 0 || !TryParseVmStat(memoryBuffer.AsSpan(0, length), out VmCounters counters)) {
            return;
        }

        long timestamp = Stopwatch.GetTimestamp();

        if (previousCountersTimestamp != 0) {
            double seconds  = Stopwatch.GetElapsedTime(previousCountersTimestamp, timestamp).TotalSeconds;
            double pageSize = Environment.SystemPageSize;

            metrics.SwapInBytesPerSecond  = RatePerSecond(
                previousCounters.SwapIns,
                counters.SwapIns,
                seconds,
                pageSize);

            metrics.SwapOutBytesPerSecond = RatePerSecond(
                previousCounters.SwapOuts,
                counters.SwapOuts,
                seconds,
                pageSize);

            metrics.PageFaultsPerSecond   = RatePerSecond(
                previousCounters.Faults,
                counters.Faults,
                seconds,
                1) ?? 0.0;

            // A major fault waited for the disk, file or swap: Windows' hard faults.
            metrics.PagesInPerSecond = RatePerSecond(
                previousCounters.MajorFaults,
                counters.MajorFaults,
                seconds,
                1);
        }

        previousCounters          = counters;
        previousCountersTimestamp = timestamp;
    }

    internal static MemoryPressure ToMemoryPressure(double someAvg10, double fullAvg10) =>
        fullAvg10 >= PressureCriticalFullPercent ? MemoryPressure.Critical
            : someAvg10 >= PressureWarningSomePercent ? MemoryPressure.Warning
            : MemoryPressure.Normal;

    private static bool TryGetAvg10(ReadOnlySpan<byte> text, ReadOnlySpan<byte> kind, out double avg10)
    {
        avg10 = 0;

        while (!text.IsEmpty) {
            int                end  = text.IndexOf((byte)'\n');
            ReadOnlySpan<byte> line = end < 0 ? text : text[..end];

            text = end < 0 ? [] : text[(end + 1)..];

            if (!line.StartsWith(kind) || line.Length == kind.Length || line[kind.Length] != (byte)' ') {
                continue;
            }

            ReadOnlySpan<byte> field = ProcFs.GetWord(line, 1);

            return field.StartsWith("avg10="u8) &&
                   Utf8Parser.TryParse(field["avg10="u8.Length..], out avg10, out int consumed) &&
                   consumed == field.Length - "avg10="u8.Length;
        }

        return false;
    }

    // MemAvailable is the kernel's own estimate of what can be had without swapping. Kernels
    // before 3.14 lack it, and there free memory and the cache stand in.
    internal static bool TryParseMemInfo(ReadOnlySpan<byte> text, out MemInfo info)
    {
        if (!ProcFs.TryGetValue(
            text,
            "MemTotal:"u8,
            0,
            out long totalKilobytes) || totalKilobytes <= 0) {
            info = default;
            return false;
        }

        ulong free    = Kilobytes(text, "MemFree:"u8);
        ulong buffers = Kilobytes(text, "Buffers:"u8);
        ulong cached  = Kilobytes(text, "Cached:"u8);

        ulong available = ProcFs.TryGetValue(
            text,
            "MemAvailable:"u8,
            0,
            out long availableKilobytes)
            ? (ulong)Math.Max(availableKilobytes, 0) * KilobyteBytes
            : free + buffers + cached;

        info = new MemInfo(
            (ulong)totalKilobytes * KilobyteBytes,
            free,
            available,
            buffers,
            cached,
            Kilobytes(text, "Dirty:"u8),
            Kilobytes(text, "Writeback:"u8),
            Kilobytes(text, "Shmem:"u8),
            Kilobytes(text, "SReclaimable:"u8),
            Kilobytes(text, "SwapTotal:"u8),
            Kilobytes(text, "SwapFree:"u8),
            Kilobytes(text, "CommitLimit:"u8),
            Kilobytes(text, "Committed_AS:"u8));

        return true;
    }

    // Lines such as "some avg10=1.25 avg60=0.40 avg300=0.10 total=12345".
    internal static bool TryParsePressure(ReadOnlySpan<byte> text, out double someAvg10, out double fullAvg10)
    {
        bool some = TryGetAvg10(text, "some"u8, out someAvg10);

        // A missing full line reads as no full stall.
        TryGetAvg10(text, "full"u8, out fullAvg10);

        return some;
    }

    internal static bool TryParseVmStat(ReadOnlySpan<byte> text, out VmCounters counters)
    {
        bool read = ProcFs.TryGetValue(
            text,
            "pswpin"u8,
            0,
            out long swapIns) &
                    ProcFs.TryGetValue(
                        text,
                        "pswpout"u8,
                        0,
                        out long swapOuts) &
                    ProcFs.TryGetValue(
                        text,
                        "pgfault"u8,
                        0,
                        out long faults) &
                    ProcFs.TryGetValue(
                        text,
                        "pgmajfault"u8,
                        0,
                        out long majorFaults);

        counters = new VmCounters(
            (ulong)Math.Max(swapIns, 0),
            (ulong)Math.Max(swapOuts, 0),
            (ulong)Math.Max(faults, 0),
            (ulong)Math.Max(majorFaults, 0));

        return read;
    }
}
#endif
