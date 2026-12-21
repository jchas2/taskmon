#if __LINUX__
using System.Buffers.Text;
using System.Collections.Immutable;
using System.Diagnostics;
using System.Globalization;
using Task.Monitor.Cli.Utils;
using Task.Monitor.System.Native;
using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.Cpu;

public partial class CpuService
{
    private const string LoadAverage = "/proc/loadavg";
    private const string Stat        = "/proc/stat";

    private readonly List<CoreTimes> currentCores  = new();
    private readonly List<CoreTimes> previousCores = new();

    private CpuTimes aggregateDelta;
    private CpuTimes currentTotal;
    private bool     cpuPrimed;
    private CpuTimes previousTotal;
    private byte[]   statBuffer = new byte[16384];

    // A /proc/stat cpu line in clock ticks. guest and guest_nice are left out: the kernel already
    // counts them in user and nice.
    internal readonly record struct CpuTimes(
        ulong User,
        ulong Nice,
        ulong System,
        ulong Idle,
        ulong IoWait,
        ulong Irq,
        ulong SoftIrq,
        ulong Steal)
    {
        // Waiting on the disk is idle time: the core had nothing to run.
        public ulong Busy  => User + Nice + System + Irq + SoftIrq;

        private static ulong Delta(ulong current, ulong previous) => current >= previous ? current - previous : 0;

        // A per-core count can step back a little, iowait above all, so a delta is never negative.
        public CpuTimes Since(CpuTimes previous) => new(
            Delta(User,    previous.User),
            Delta(Nice,    previous.Nice),
            Delta(System,  previous.System),
            Delta(Idle,    previous.Idle),
            Delta(IoWait,  previous.IoWait),
            Delta(Irq,     previous.Irq),
            Delta(SoftIrq, previous.SoftIrq),
            Delta(Steal,   previous.Steal));

        public ulong Total => Busy + Idle + IoWait + Steal;
    }

    internal readonly record struct CoreTimes(int Cpu, CpuTimes Times);

    // Busy time as a share of the time that passed. Steal, the time a hypervisor gave to other
    // machines, counts in the total but as neither user, kernel nor idle time.
    internal static void FillCpuMetrics(CpuMetrics metrics, CpuTimes delta)
    {
        ulong total = delta.Total;

        if (total == 0) {
            return;
        }

        metrics.CpuPercentUserTime   = (double)(delta.User + delta.Nice) / total;
        metrics.CpuPercentKernelTime = (double)(delta.System + delta.Irq + delta.SoftIrq) / total;
        metrics.CpuPercentIdleTime   = (double)(delta.Idle + delta.IoWait) / total;
        metrics.CpuTotalTime         = metrics.CpuPercentKernelTime + metrics.CpuPercentUserTime;

        // Interrupt handlers and the softirq work they defer: Linux's answer to Windows' DPC and
        // interrupt time, so a bad driver shows the same way.
        metrics.DriverTimePercent = (double)(delta.Irq + delta.SoftIrq) / total * 100.0;
    }

    private void KeepCurrent()
    {
        previousCores.Clear();
        previousCores.AddRange(currentCores);
        previousTotal = currentTotal;
    }

    private void OnDoWorkCpuCore(CpuInfo cpuInfo)
    {
        int  length = ProcFs.Read(Stat, ref statBuffer, out int error);
        bool read   = length > 0 && TryParseStat(statBuffer.AsSpan(0, length), out currentTotal, currentCores);

        if (IsFirstCycle) {
            Trace.WriteLine(read
                ? $"{ServiceName}: {Stat} OK, {currentCores.Count} processors"
                : $"{ServiceName}: {Stat} FAILED {ErrorCodes.Describe(error)}");
        }

        if (!read) {
            TraceEx.WriteLineOnce($"{nameof(CpuService)} {Stat}", $"{ServiceName}: {Stat} FAILED {ErrorCodes.Describe(error)}");
            return;
        }

        // A processor taken offline or brought back changes the list: start again from this read.
        if (!cpuPrimed || !SameProcessors(currentCores, previousCores)) {
            KeepCurrent();
            cpuPrimed      = true;
            aggregateDelta = default;
            return;
        }

        ImmutableArray<CpuInfo.CpuCoreMetric>.Builder builder =
            ImmutableArray.CreateBuilder<CpuInfo.CpuCoreMetric>(currentCores.Count);

        for (int i = 0; i < currentCores.Count; i++) {
            CpuTimes delta = currentCores[i].Times.Since(previousCores[i].Times);
            ulong    total = delta.Total;

            double busy = total > 0 ? Math.Clamp((double)delta.Busy / total, 0.0, 1.0) : 0.0;

            builder.Add(new CpuInfo.CpuCoreMetric(currentCores[i].Cpu.ToString(CultureInfo.InvariantCulture), busy));
        }

        builder.Sort(static (left, right) => CpuCoreMetricOrdering.Compare(left.Name, right.Name));
        cpuInfo.CoreMetrics = builder.ToImmutable();

        aggregateDelta = currentTotal.Since(previousTotal);
        KeepCurrent();
    }

    private void OnDoWorkCpuMetrics(CpuInfo cpuInfo) => FillCpuMetrics(cpuInfo.Metrics, aggregateDelta);

    // The 1-minute load average per core, as macOS reports it. Linux counts tasks waiting on the
    // disk in the load as well as those waiting for a core, which the health rule allows for: it
    // only looks at the queue while the CPU is busy.
    private void OnDoWorkPressureMetrics(CpuInfo cpuInfo)
    {
        int    length = ProcFs.Read(LoadAverage, ref statBuffer, out int error);
        double load   = 0;

        bool read = length > 0 &&
                    Utf8Parser.TryParse(ProcFs.GetWord(statBuffer.AsSpan(0, length), 0), out load, out _) &&
                    load >= 0;

        if (IsFirstCycle) {
            Trace.WriteLine(read
                ? $"{ServiceName}: {LoadAverage} OK"
                : $"{ServiceName}: {LoadAverage} FAILED {ErrorCodes.Describe(error)}, no run queue");
        }

        if (read) {
            cpuInfo.Metrics.RunQueuePerCore = load / Environment.ProcessorCount;
        }
    }

    private void OnStartCpuCore() => ResetCpuState();

    private void OnStopCpuCore() => ResetCpuState();

    private void ResetCpuState()
    {
        currentCores.Clear();
        previousCores.Clear();
        aggregateDelta = default;
        currentTotal   = default;
        cpuPrimed      = false;
        previousTotal  = default;
    }

    private static bool SameProcessors(List<CoreTimes> current, List<CoreTimes> previous)
    {
        if (current.Count != previous.Count) {
            return false;
        }

        for (int i = 0; i < current.Count; i++) {
            if (current[i].Cpu != previous[i].Cpu) {
                return false;
            }
        }

        return true;
    }

    // Reads one cpu line's times, after its name. Older kernels end the line early, and those
    // fields read as 0.
    internal static bool TryParseCpuTimes(ReadOnlySpan<byte> fields, out CpuTimes times)
    {
        Span<ulong> values = stackalloc ulong[8];

        for (int i = 0; i < values.Length; i++) {
            ReadOnlySpan<byte> word = ProcFs.GetWord(fields, i);

            if (word.IsEmpty) {
                break;
            }

            if (!Utf8Parser.TryParse(word, out values[i], out int consumed) || consumed != word.Length) {
                times = default;
                return false;
            }
        }

        times = new CpuTimes(
            values[0],
            values[1],
            values[2],
            values[3],
            values[4],
            values[5],
            values[6],
            values[7]);

        return true;
    }

    // The "cpu" line totals every processor and each "cpuN" line is one processor. Only online
    // processors have a line.
    internal static bool TryParseStat(ReadOnlySpan<byte> stat, out CpuTimes total, List<CoreTimes> cores)
    {
        bool foundTotal = false;

        total = default;
        cores.Clear();

        while (!stat.IsEmpty) {
            int                end  = stat.IndexOf((byte)'\n');
            ReadOnlySpan<byte> line = end < 0 ? stat : stat[..end];

            stat = end < 0 ? [] : stat[(end + 1)..];

            if (!line.StartsWith("cpu"u8)) {
                continue;
            }

            int                nameEnd = line.IndexOf((byte)' ');
            ReadOnlySpan<byte> number  = nameEnd < 0 ? [] : line[3..nameEnd];

            if (nameEnd < 0 || !TryParseCpuTimes(line[nameEnd..], out CpuTimes times)) {
                return false;
            }

            if (number.IsEmpty) {
                total      = times;
                foundTotal = true;
            }
            else if (Utf8Parser.TryParse(number, out int cpu, out int consumed) && consumed == number.Length) {
                cores.Add(new CoreTimes(cpu, times));
            }
        }

        return foundTotal && cores.Count > 0;
    }
}
#endif
