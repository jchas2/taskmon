#if __APPLE__
using System.Diagnostics;
using System.Runtime.InteropServices;
using Task.Monitor.Cli.Utils;
using Task.Monitor.Interop.Mach;
using Task.Monitor.System.Native;

namespace Task.Monitor.System.Services.Memory;

public partial class MemoryService
{
    private MachHost.VmStatistics64 vmStats;
    
    private ulong totalPhysical;
    private long  pageSize;

    private ulong previousFaults;
    private ulong previousSwapIns;
    private ulong previousSwapOuts;
    private long  previousSwapTimestamp;

    private const string MemoryPressureLevelKey = "kern.memorystatus_vm_pressure_level";
    private const int    PressureLevelWarning   = 2;
    private const int    PressureLevelCritical  = 4;

    private void OnDoWorkMemoryCompressionMetrics(MemoryInfo memoryInfo)
    {
        if (totalPhysical == 0 || pageSize == 0) {
            return;
        }

        ulong page          = (ulong)pageSize;

        ulong freeBytes     = vmStats.free_count * page;
        ulong standbyBytes  = vmStats.inactive_count * page;
        ulong modifiedBytes = vmStats.compressor_page_count * page;
        ulong accounted     = freeBytes + standbyBytes + modifiedBytes;
        ulong inUseBytes    = totalPhysical > accounted ? totalPhysical - accounted : 0;

        memoryInfo.Metrics.FreeBytes          = freeBytes;
        memoryInfo.Metrics.StandbyBytes       = standbyBytes;
        memoryInfo.Metrics.ModifiedBytes      = modifiedBytes;
        memoryInfo.Metrics.InUseBytes         = inUseBytes;

        memoryInfo.Metrics.FreeBytesRatio     = (double)freeBytes / totalPhysical;
        memoryInfo.Metrics.StandbyBytesRatio  = (double)standbyBytes / totalPhysical;
        memoryInfo.Metrics.ModifiedBytesRatio = (double)modifiedBytes / totalPhysical;
        memoryInfo.Metrics.InUseBytesRatio    = (double)inUseBytes / totalPhysical;
    }

    private void OnDoWorkMemoryMetrics(MemoryInfo memoryInfo)
    {
        bool read = TryReadVmStatistics(out vmStats, out int result);

        if (IsFirstCycle) {
            Trace.WriteLine(read
                ? $"{ServiceName}: host_statistics64 OK"
                : $"{ServiceName}: host_statistics64 FAILED {ErrorCodes.DescribeKernReturn(result)}");
        }

        if (!read) {
            TraceEx.WriteLineOnce(
                $"{nameof(MemoryService)} host_statistics64",
                $"{ServiceName}: host_statistics64 FAILED {ErrorCodes.DescribeKernReturn(result)}");

            return;
        }

        pageSize = Environment.SystemPageSize;
        
        totalPhysical = Sysctl.TryGetInt64("hw.memsize", out long memSize) && memSize > 0
            ? (ulong)memSize
            : 0;

        ulong usedBytes = UsedMemoryPages(vmStats) * (ulong)pageSize;

        memoryInfo.Metrics.TotalPhysical     = totalPhysical;
        memoryInfo.Metrics.AvailablePhysical = totalPhysical > usedBytes
        
            ? totalPhysical - usedBytes
            : 0;

        memoryInfo.Metrics.TotalVirtual     = 0;
        memoryInfo.Metrics.AvailableVirtual = 0;

        bool swapRead = ReadSwapUsage(memoryInfo);

        if (IsFirstCycle) {
            Trace.WriteLine(swapRead
                ? $"{ServiceName}: sysctl vm.swapusage OK"
                : $"{ServiceName}: sysctl vm.swapusage FAILED, no swap size");
        }

        ReadSwapRates(memoryInfo);

        memoryInfo.Metrics.AvailablePhysicalRatio = totalPhysical > 0
            ? 1.0 - memoryInfo.Metrics.AvailablePhysical / (double)totalPhysical
            : 0.0;

        memoryInfo.Metrics.AvailablePageFileRatio = memoryInfo.Metrics.TotalPageFile > 0
            ? 1.0 - memoryInfo.Metrics.AvailablePageFile / (double)memoryInfo.Metrics.TotalPageFile
            : 0.0;

        memoryInfo.Metrics.AvailableVirtualRatio = 0.0;
    }

    private void OnDoWorkPressureMetrics(MemoryInfo memoryInfo)
    {
        bool read = Sysctl.TryGetInt32(MemoryPressureLevelKey, out int level);

        if (IsFirstCycle) {
            Trace.WriteLine(read
                ? $"{ServiceName}: sysctl {MemoryPressureLevelKey} OK"
                : $"{ServiceName}: sysctl {MemoryPressureLevelKey} FAILED, no memory pressure");
        }

        if (read) {
            memoryInfo.Metrics.Pressure = ToMemoryPressure(level);
        }
    }

    internal static double? PagesPerSecondInBytes(
        ulong  previous,
        ulong  current,
        double seconds,
        long   pageSize) =>
        seconds > 0 && current >= previous
            ? (current - previous) * (double)pageSize / seconds
            : null;

    private void ReadSwapRates(MemoryInfo memoryInfo)
    {
        long timestamp = Stopwatch.GetTimestamp();

        if (previousSwapTimestamp != 0) {
            double seconds = Stopwatch.GetElapsedTime(previousSwapTimestamp, timestamp).TotalSeconds;

            memoryInfo.Metrics.SwapInBytesPerSecond  = PagesPerSecondInBytes(
                previousSwapIns,
                vmStats.swapins,
                seconds,
                pageSize);

            memoryInfo.Metrics.SwapOutBytesPerSecond = PagesPerSecondInBytes(
                previousSwapOuts,
                vmStats.swapouts,
                seconds,
                pageSize);

            memoryInfo.Metrics.PageFaultsPerSecond   = PagesPerSecondInBytes(
                previousFaults,
                vmStats.faults,
                seconds,
                1) ?? 0.0;
        }

        previousFaults        = vmStats.faults;
        previousSwapIns       = vmStats.swapins;
        previousSwapOuts      = vmStats.swapouts;
        previousSwapTimestamp = timestamp;
    }

    private static unsafe bool ReadSwapUsage(MemoryInfo memoryInfo)
    {
        ReadOnlySpan<int> name = [(int)Sys.Selectors.CTL_VM, Sys.VM_SWAPUSAGE];
        
        byte* buffer = null;
        int   length = 0;
        bool  read   = Sysctl.TryRead(name, ref buffer, ref length);
        
        using HGlobalScope scope = new((nint)buffer);

        if (!read || length != sizeof(Sys.XswUsage)) {
            return false;
        }

        Sys.XswUsage* xsw = (Sys.XswUsage*)buffer;
        
        memoryInfo.Metrics.TotalPageFile     = xsw->total;
        memoryInfo.Metrics.AvailablePageFile = xsw->avail;

        return true;
    }

    internal static MemoryPressure ToMemoryPressure(int level) => level switch {
        PressureLevelCritical => MemoryPressure.Critical,
        PressureLevelWarning  => MemoryPressure.Warning,
                            _ => MemoryPressure.Normal
    };

    private static bool TryReadVmStatistics(out MachHost.VmStatistics64 info, out int result)
    {
        info = default;

        nint host  = MachHost.host_self();
        int  count = Marshal.SizeOf<MachHost.VmStatistics64>() / sizeof(int);
        
        using HGlobalScope buffer = HGlobalScope.Allocate(Marshal.SizeOf<MachHost.VmStatistics64>());

        result = MachHost.host_statistics64(
            host,
            MachHost.HOST_VM_INFO64,
            buffer,
            ref count);

        if (result != 0) {
            return false;
        }

        info = Marshal.PtrToStructure<MachHost.VmStatistics64>(buffer);
        return true;
    }

    // Activity Monitor's "Memory Used"; the active and inactive lists also hold the reclaimable file cache.
    internal static ulong UsedMemoryPages(in MachHost.VmStatistics64 stats) =>
        (ulong)Math.Max(0L, (long)stats.internal_page_count - stats.purgeable_count) +
        stats.wire_count +
        stats.compressor_page_count;
}
#endif
