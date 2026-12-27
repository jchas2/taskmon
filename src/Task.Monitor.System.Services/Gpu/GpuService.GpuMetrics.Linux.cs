#if __LINUX__
using System.Buffers.Text;
using System.Diagnostics;
using Task.Monitor.System.Native;
using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.Gpu;

public partial class GpuService
{
    private const double PercentPerFraction = 100.0;

    private byte[] sysfsBuffer = new byte[64];

    private void OnDoWorkGpuMemoryMetrics(GpuInfo gpuInfo)
    {
        GpuMetrics metrics = gpuInfo.Metrics;

        foreach (LinuxAdapter adapter in adapters) {
            GpuDeviceMetrics device = ReadAdapterMetrics(adapter, out string usageSource, out string memorySource);

            if (IsFirstCycle) {
                Trace.WriteLine($"{ServiceName}: adapter {adapter.Device.Index} usage from {usageSource}, memory from {memorySource}");
            }

            metrics.Devices.Add(device);

            metrics.GpuPercentTime              = Math.Max(metrics.GpuPercentTime, device.GpuPercentTime);
            metrics.AvailableGpuMemory         += device.AvailableGpuMemory;
            metrics.TotalSharedGpuMemory       += device.TotalSharedGpuMemory;
            metrics.AvailableSharedGpuMemory   += device.AvailableSharedGpuMemory;
            metrics.TotalCombinedGpuMemory     += device.TotalCombinedGpuMemory;
            metrics.AvailableCombinedGpuMemory += device.AvailableCombinedGpuMemory;
        }

        if (DeviceWatch.HasChanged()) {
            Trace.WriteLine($"{ServiceName}: PCI devices or DRM cards changed, scanning again");
            RequestImmediateRefresh();
        }
    }

    private void OnDoWorkGpuPidMetrics(GpuInfo gpuInfo)
    {
        Dictionary<int, double> processes = gpuInfo.Metrics.ProcessPercentTime;

        SampleDrmClients(processes);

        foreach (LinuxAdapter adapter in adapters) {
            if (adapter.NvmlHandle == nint.Zero) {
                continue;
            }

            ulong lastSeen = adapter.NvmlLastSeen;

            NvmlLibrary.TryGetProcessUtilization(adapter.NvmlHandle, ref lastSeen, processes);
            adapter.NvmlLastSeen = lastSeen;
        }

        if (IsFirstCycle) {
            Trace.WriteLine(
                $"{ServiceName}: /proc/<pid>/fdinfo OK, {drmClients.Count} DRM clients in " +
                $"{drmProcesses.Values.Count(process => process.FdInfoPaths.Length > 0)} processes");
        }
    }

    private void OnStartGpuPidMetrics() => ResetDrmClients();

    private void OnStopGpuPidMetrics()
    {
        ResetDrmClients();

        if (nvmlInitialised) {
            NvmlLibrary.Shutdown();
        }

        adapters        = [];
        nvmlInitialised = false;
    }

    private GpuDeviceMetrics ReadAdapterMetrics(LinuxAdapter adapter, out string usageSource, out string memorySource)
    {
        GpuDevice device = adapter.Device;

        double busy;

        if (ReadSysfsLong(adapter.BusyPercentPath) is { } percent) {
            busy        = percent / PercentPerFraction;
            usageSource = "gpu_busy_percent";
        }
        else if (adapter.NvmlHandle != nint.Zero && NvmlLibrary.TryGetUtilization(adapter.NvmlHandle, out double fraction)) {
            busy        = fraction;
            usageSource = "NVML";
        }
        else {
            busy        = deviceBusy.GetValueOrDefault(adapter.Name);
            usageSource = "fdinfo";
        }

        long dedicatedTotal = device.DedicatedVideoMemory;
        long sharedTotal    = device.SharedSystemMemory;
        long dedicatedUsed;
        long sharedUsed;

        if (ReadSysfsLong(adapter.VramUsedPath) is { } vramUsed) {
            dedicatedUsed = vramUsed;
            sharedUsed    = ReadSysfsLong(adapter.GttUsedPath) ?? 0;
            memorySource  = "mem_info_vram_used";
        }
        else if (adapter.NvmlHandle != nint.Zero && NvmlLibrary.TryGetMemory(adapter.NvmlHandle, out long nvmlTotal, out long nvmlUsed)) {
            dedicatedTotal = nvmlTotal;
            dedicatedUsed  = nvmlUsed;
            sharedUsed     = 0;
            memorySource   = "NVML";
        }
        else {
            (dedicatedUsed, sharedUsed) = deviceMemory.GetValueOrDefault(adapter.Name);
            memorySource                = "fdinfo";
        }

        // The memory an Intel GPU's firmware sets aside counts as its own, but its size can't be read.
        if (dedicatedTotal == 0) {
            sharedUsed    += dedicatedUsed;
            dedicatedUsed  = 0;
        }

        long dedicatedAvailable = Math.Max(0, dedicatedTotal - dedicatedUsed);
        long sharedAvailable    = Math.Max(0, sharedTotal - sharedUsed);

        return new GpuDeviceMetrics {
            Index                      = device.Index,
            AdapterLuid                = device.AdapterLuid,
            GpuPercentTime             = Math.Clamp(busy, 0.0, 1.0),
            TotalGpuMemory             = dedicatedTotal,
            AvailableGpuMemory         = dedicatedAvailable,
            TotalSharedGpuMemory       = sharedTotal,
            AvailableSharedGpuMemory   = sharedAvailable,
            TotalCombinedGpuMemory     = dedicatedTotal + sharedTotal,
            AvailableCombinedGpuMemory = dedicatedAvailable + sharedAvailable
        };
    }

    private long? ReadSysfsLong(string? path)
    {
        if (path == null) {
            return null;
        }

        int length = ProcFs.Read(path, ref sysfsBuffer, out _);

        return length > 0 && Utf8Parser.TryParse(sysfsBuffer.AsSpan(0, length), out long value, out _) 
            ? value 
            : null;
    }
}
#endif
