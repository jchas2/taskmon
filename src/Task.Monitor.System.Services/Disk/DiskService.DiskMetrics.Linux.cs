#if __LINUX__
using System.Buffers.Text;
using System.Diagnostics;
using Task.Monitor.Cli.Utils;
using Task.Monitor.System.Native;
using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.Disk;

// A disk's counters from one /proc/diskstats line. The kernel counts transfers in 512-byte sectors
// and times in milliseconds.
internal readonly record struct DiskCounters(
    long SectorsRead,
    long SectorsWritten,
    long Operations,
    long ServiceMs,
    long BusyMs,
    long QueueMs);

public partial class DiskService
{
    private const string DiskStatsPath           = "/proc/diskstats";
    private const int    MaxDiskNameLength       = 64;
    private const double MillisecondsPerSecond   = 1000.0;

    // The fields of a diskstats line, from 0: major, minor, name, then the counters iostats.rst
    // numbers from 1. Older kernels stop after field 13; newer ones add discards and flushes.
    private const int NameField           = 2;
    private const int ReadsField          = 3;
    private const int SectorsReadField    = 5;
    private const int ReadMsField         = 6;
    private const int WritesField         = 7;
    private const int SectorsWrittenField = 9;
    private const int WriteMsField        = 10;
    private const int BusyMsField         = 12;
    private const int QueueMsField        = 13;

    private readonly HashSet<string> otherBlockDevices = new(StringComparer.Ordinal);
    private readonly HashSet<string> sampledDisks      = new(StringComparer.Ordinal);

    private byte[] diskStatsBuffer         = new byte[8192];
    private byte[] mountInfoBuffer         = new byte[16384];
    private byte[] previousMountInfo       = new byte[16384];
    private int    previousMountInfoLength = -1;
    private bool   noteOtherBlockDevices   = true;

    private void ApplyDiskSample(
        string          name,
        int             index,
        in DiskCounters counters,
        long            now)
    {
        long readBytes  = counters.SectorsRead * SectorBytes;
        long writeBytes = counters.SectorsWritten * SectorBytes;

        if (!states.TryGetValue(name, out DiskState? state)) {
            states[name] = new DiskState {
                Index               = index,
                PreviousReadBytes   = readBytes,
                PreviousWriteBytes  = writeBytes,
                PreviousTime        = counters.BusyMs,
                PreviousOperations  = counters.Operations,
                PreviousServiceTime = counters.ServiceMs,
                PreviousQueueTime   = counters.QueueMs,
                PreviousTimestamp   = now
            };

            return;
        }

        double elapsedSeconds = Stopwatch.GetElapsedTime(state.PreviousTimestamp, now).TotalSeconds;

        if (elapsedSeconds <= 0.0) {
            return;
        }

        double elapsedMs       = elapsedSeconds * MillisecondsPerSecond;
        long   operationsDelta = counters.Operations - state.PreviousOperations;

        state.Index = index;

        state.ReadBytesPerSecond = CounterRate.Accumulate(
            readBytes,
            ref state.PreviousReadBytes,
            ref state.TotalBytesRead,
            elapsedSeconds);

        state.WriteBytesPerSecond = CounterRate.Accumulate(
            writeBytes,
            ref state.PreviousWriteBytes,
            ref state.TotalBytesWritten,
            elapsedSeconds);

        state.PercentActiveTime = Math.Clamp(100.0 * Math.Max(0, counters.BusyMs - state.PreviousTime) / elapsedMs, 0.0, 100.0);
        state.LatencyMs         = operationsDelta > 0 ? Math.Max(0, counters.ServiceMs - state.PreviousServiceTime) / (double)operationsDelta : 0.0;
        state.QueueLength       = Math.Max(0, counters.QueueMs - state.PreviousQueueTime) / elapsedMs;

        state.PreviousTime        = counters.BusyMs;
        state.PreviousOperations  = counters.Operations;
        state.PreviousServiceTime = counters.ServiceMs;
        state.PreviousQueueTime   = counters.QueueMs;
        state.PreviousTimestamp   = now;
    }

    private void CheckMounts()
    {
        // Mounting or unmounting changes the volumes; diskstats doesn't show it.
        int length = ProcFs.Read(MountInfo.MountInfoPath, ref mountInfoBuffer, out _);

        if (length < 0 ||
            (previousMountInfoLength >= 0 && 
             mountInfoBuffer.AsSpan(0, length).SequenceEqual(previousMountInfo.AsSpan(0, previousMountInfoLength)))) {

            return;
        }

        if (previousMountInfoLength >= 0) {
            RequestImmediateRefresh();
        }

        (mountInfoBuffer, previousMountInfo) = (previousMountInfo, mountInfoBuffer);
        previousMountInfoLength              = length;
    }

    private void CheckUnplugged()
    {
        // A disk that was sampled and is no longer in diskstats was unplugged. Only a disk sampled
        // before counts: one the specs list but diskstats never had would ask for a rescan every
        // sample, and the rescan wakes the worker at once. A disk gone from the specs gives up its
        // index, which another disk may now hold, until PruneMissing drops it.
        bool unplugged = false;

        foreach ((string name, DiskState state) in states) {
            if (sampledDisks.Contains(name)) {
                continue;
            }

            if (diskIndexes.ContainsKey(name)) {
                unplugged = true;
            }
            else {
                state.Index = -1;
            }
        }

        if (unplugged) {
            RequestImmediateRefresh();
        }
    }

    private void OnDiskSpecsBuilt()
    {
        otherBlockDevices.Clear();
        noteOtherBlockDevices = true;
    }

    private void OnDoWorkDiskMetrics(DiskInfo diskInfo)
    {
        int length = ProcFs.Read(DiskStatsPath, ref diskStatsBuffer, out int error);

        if (length < 0) {
            string failure = $"{ServiceName}: {DiskStatsPath} FAILED {ErrorCodes.Describe(error)}";

            if (IsFirstCycle) {
                Trace.WriteLine(failure);
            }

            TraceEx.WriteLineOnce($"{nameof(DiskService)} {DiskStatsPath}", failure);
            return;
        }

        SampleDiskStats(diskStatsBuffer.AsSpan(0, length));

        if (IsFirstCycle) {
            Trace.WriteLine($"{ServiceName}: {DiskStatsPath} OK, {sampledDisks.Count} disks read");
        }

        CheckUnplugged();
        PruneMissing(sampledDisks.Contains);
        BuildMetrics(diskInfo.Metrics);
        CheckMounts();
    }

    partial void OnStartDiskMetrics() => CheckMounts();

    private void OnStopDiskMetrics()
    {
        otherBlockDevices.Clear();
        sampledDisks.Clear();
        previousMountInfoLength = -1;
        noteOtherBlockDevices   = true;
    }

    private void SampleDiskStats(ReadOnlySpan<byte> text)
    {
        Dictionary<string, int>.AlternateLookup<ReadOnlySpan<char>> disks  = diskIndexes.GetAlternateLookup<ReadOnlySpan<char>>();
        HashSet<string>.AlternateLookup<ReadOnlySpan<char>>         others = otherBlockDevices.GetAlternateLookup<ReadOnlySpan<char>>();

        Span<char> nameChars = stackalloc char[MaxDiskNameLength];
        long       now       = Stopwatch.GetTimestamp();

        sampledDisks.Clear();

        foreach (Range range in text.Split((byte)'\n')) {
            if (!TryParseDiskStatsLine(text[range], out ReadOnlySpan<byte> nameBytes, out DiskCounters counters) ||
                nameBytes.Length > MaxDiskNameLength) {

                continue;
            }

            // Kernel block device names are ASCII.
            for (int i = 0; i < nameBytes.Length; i++) {
                nameChars[i] = (char)nameBytes[i];
            }

            ReadOnlySpan<char> nameSpan = nameChars[..nameBytes.Length];

            if (disks.TryGetValue(nameSpan, out string? name, out int index)) {
                sampledDisks.Add(name);

                ApplyDiskSample(
                    name,
                    index,
                    counters,
                    now);
            }
            else if (others.Add(nameSpan) && !noteOtherBlockDevices) {
                RequestImmediateRefresh();
            }
        }

        noteOtherBlockDevices = false;
    }

    internal static bool TryParseDiskStatsLine(ReadOnlySpan<byte> line, out ReadOnlySpan<byte> name, out DiskCounters counters)
    {
        Span<long> values = stackalloc long[QueueMsField + 1];

        name     = [];
        counters = default;

        int field = 0;

        foreach (Range range in line.SplitAny(" \t"u8)) {
            ReadOnlySpan<byte> word = line[range];

            if (word.IsEmpty) {
                continue;
            }

            if (field == NameField) {
                name = word;
            }
            else if (!Utf8Parser.TryParse(word, out values[field], out int consumed) || consumed != word.Length) {
                return false;
            }

            if (++field == values.Length) {
                break;
            }
        }

        if (field < values.Length) {
            return false;
        }

        counters = new DiskCounters(
            values[SectorsReadField],
            values[SectorsWrittenField],
            values[ReadsField] + values[WritesField],
            values[ReadMsField] + values[WriteMsField],
            values[BusyMsField],
            values[QueueMsField]);

        return true;
    }
}
#endif
