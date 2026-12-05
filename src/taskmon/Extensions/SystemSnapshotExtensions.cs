using System.Globalization;
using Task.Monitor.Cli.Utils;
using Task.Monitor.Resources;
using Task.Monitor.System.Services;
using Task.Monitor.System.Services.Cpu;
using Task.Monitor.System.Services.Disk;
using Task.Monitor.System.Services.Gpu;
using Task.Monitor.System.Services.Memory;
using Task.Monitor.System.Services.Network;

namespace Task.Monitor.Extensions;

public static class SystemSnapshotExtensions
{
    private static DiskDevice? FindDisk(SystemSnapshot? snapshot, string componentId) =>
        int.TryParse(componentId, out int index)
            ? snapshot?.Disk?.Specs.Devices.FirstOrDefault(device => device.Index == index)
            : null;

    private static GpuDevice? FindGpu(SystemSnapshot? snapshot, string componentId) =>
        long.TryParse(componentId, out long luid)
            ? snapshot?.Gpu?.Specs.Devices.FirstOrDefault(device => device.AdapterLuid == luid)
            : null;

    private static string? FirstIPv4Address(NetworkSpecs specs, string connectionType)
    {
        foreach (NetworkDevice device in specs.Devices) {
            if (!device.IsActive || !device.CountsTowardAggregate) {
                continue;
            }

            if (!string.Equals(device.ConnectionType, connectionType, StringComparison.Ordinal)) {
                continue;
            }

            if (device.IPv4Addresses.Length > 0) {
                return device.IPv4Addresses[0];
            }
        }

        return null;
    }

    public static string ToAddressList(this string[] addresses) =>
        addresses.Length > 0
            ? string.Join(", ", addresses)
            : Constants.NotAvailable;

    public static string ToCombinedGpuMemoryAvailableFormattedBytes(this GpuMetrics metrics) =>
        metrics.AvailableCombinedGpuMemory.ToFormattedByteSize();

    public static string ToCombinedGpuMemoryCapacity(this GpuMetrics metrics) =>
        metrics.TotalCombinedGpuMemory.ToFormattedByteSize();

    public static string ToCombinedGpuMemoryPercentage(this GpuMetrics metrics) =>
        $"{metrics.ToCombinedGpuMemoryRatio():000.0%}";

    public static string ToCombinedGpuMemoryPercentage(this GpuDeviceMetrics device) =>
        $"{device.ToCombinedGpuMemoryRatio():000.0%}";

    public static double ToCombinedGpuMemoryRatio(this GpuMetrics metrics) =>
        metrics.TotalCombinedGpuMemory > 0
            ? 1.0 - (double)(metrics.AvailableCombinedGpuMemory) / (double)(metrics.TotalCombinedGpuMemory)
            : 0.0;

    public static double ToCombinedGpuMemoryRatio(this GpuDeviceMetrics device) =>
        UsedRatio(device.TotalCombinedGpuMemory, device.AvailableCombinedGpuMemory);

    public static string ToCombinedGpuMemoryRatioFormattedBytes(this GpuMetrics metrics) =>
        (metrics.TotalCombinedGpuMemory - metrics.AvailableCombinedGpuMemory).ToFormattedByteSize() + "/" +
         metrics.TotalCombinedGpuMemory.ToFormattedByteSize();

    public static string ToCombinedGpuMemoryRatioFormattedBytes(this GpuDeviceMetrics device) =>
        UsedOverTotalBytes(device.TotalCombinedGpuMemory, device.AvailableCombinedGpuMemory);

    public static string ToCpuChartTitle(this CpuMetrics metrics) =>
        string.Format(CultureInfo.CurrentCulture, Strings.SnapshotCpuTotal, metrics.CpuPercentKernelTime + metrics.CpuPercentUserTime);

    public static string ToCpuFrequencyGhz(this CpuSpecs specs) =>
        $"{specs.CpuFrequency / 1000.0:0.00} GHz";

    public static string ToCpuL1Cache(this CpuSpecs specs) => specs.CpuL1CacheBytes.ToFormattedByteSize();
    public static string ToCpuL2Cache(this CpuSpecs specs) => specs.CpuL2CacheBytes.ToFormattedByteSize();
    public static string ToCpuL3Cache(this CpuSpecs specs) => specs.CpuL3CacheBytes.ToFormattedByteSize();

    public static string ToCpuPercentage(this CpuMetrics metrics)
    {
        double totalCpu = metrics.CpuPercentKernelTime + metrics.CpuPercentUserTime;
        return $"{totalCpu:000.0%}";
    }

    public static string ToCpuSocketCount(this CpuSpecs specs) =>
        specs.CpuSockets == 0 ? "1" : specs.CpuSockets.ToString();

    public static string ToCpuVirtualization(this CpuSpecs specs) =>
        specs.CpuVirtualizationFirmwareEnabled ? Strings.CommonEnabled : Strings.CommonDisabled;

    public static string ToDiskActiveTimePercentage(this DiskMetrics metrics) =>
        $"{metrics.ToDiskActiveTimeRatio():000.0%}";

    public static string ToDiskActiveTimePercentage(this DiskDeviceMetrics device) =>
        $"{device.ToDiskActiveTimeRatio():000.0%}";

    public static double ToDiskActiveTimeRatio(this DiskMetrics metrics) =>
        Math.Clamp(metrics.PercentActiveTime / 100.0, 0.0, 1.0);

    public static double ToDiskActiveTimeRatio(this DiskDeviceMetrics device) =>
        Math.Clamp(device.PercentActiveTime / 100.0, 0.0, 1.0);

    public static string ToDiskLabel(this SystemSnapshot? snapshot, string componentId) =>
        FindDisk(snapshot, componentId) is { } disk
            ? string.Format(
                CultureInfo.CurrentCulture,
                Strings.SnapshotDiskLabel,
                disk.Index,
                disk.Model)
            : string.Format(CultureInfo.CurrentCulture, Strings.SnapshotDiskLabelShort, componentId);

    public static string ToDiskName(this SystemSnapshot? snapshot, string componentId) =>
        FindDisk(snapshot, componentId) is { Model: { Length: > 0 } and not Constants.NotAvailable } disk
            ? disk.Model
            : string.Empty;

    public static string ToDiskReadRate(this DiskMetrics metrics) =>
        metrics.ReadBytesPerSecond.ToFormattedByteRate();

    public static string ToDiskReadRate(this DiskDeviceMetrics device) =>
        device.ReadBytesPerSecond.ToFormattedByteRate();

    public static long ToDiskTotalCapacity(this DiskSpecs specs)
    {
        long capacity = 0;

        foreach (DiskDevice device in specs.Devices) {
            capacity += device.Capacity;
        }

        return capacity;
    }

    public static double ToDiskTransferBytesPerSecond(this DiskMetrics metrics) =>
        metrics.ReadBytesPerSecond + metrics.WriteBytesPerSecond;

    public static double ToDiskTransferBytesPerSecond(this DiskDeviceMetrics device) =>
        device.ReadBytesPerSecond + device.WriteBytesPerSecond;

    public static string ToDiskTransferRate(this DiskMetrics metrics) =>
        metrics.ToDiskTransferBytesPerSecond().ToFormattedByteRate();

    public static string ToDiskTransferRate(this DiskDeviceMetrics device) =>
        device.ToDiskTransferBytesPerSecond().ToFormattedByteRate();

    public static string ToDiskWriteRate(this DiskMetrics metrics) =>
        metrics.WriteBytesPerSecond.ToFormattedByteRate();

    public static string ToDiskWriteRate(this DiskDeviceMetrics device) =>
        device.WriteBytesPerSecond.ToFormattedByteRate();

    public static string ToDisplayName(this GpuDevice device) =>
        device.Description is { Length: > 0 } and not "N/A"
            ? string.Format(
                CultureInfo.CurrentCulture,
                Strings.SnapshotGpuName,
                device.Index,
                device.Description)
            : string.Format(CultureInfo.CurrentCulture, Strings.SnapshotGpuNameShort, device.Index);

    public static string ToDisplayName(this DiskDevice device)
    {
        string volumes = string.Join(
            " ",
            device.Volumes
                .SelectMany(volume => volume.MountPoints)
                .Select(mountPoint => mountPoint.TrimEnd('\\'))
                .Where(mountPoint => mountPoint.Length > 0));

        string model = device.Model is { Length: > 0 } and not "N/A" ? device.Model : Strings.SnapshotDiskModelUnknown;

        return volumes.Length > 0
            ? string.Format(
                CultureInfo.CurrentCulture,
                Strings.SnapshotDiskNameWithVolumes,
                device.Index,
                model,
                volumes)
            : string.Format(
                CultureInfo.CurrentCulture,
                Strings.SnapshotDiskName,
                device.Index,
                model);
    }

    public static string ToDisplayName(this NetworkDevice device)
    {
        if (device.FriendlyName is { Length: > 0 }) {
            return device.FriendlyName;
        }

        return device.Description is { Length: > 0 } ? device.Description : Strings.SnapshotAdapter;
    }

    public static string ToDisplayName(this NetworkDeviceMetrics device) =>
        device.FriendlyName is { Length: > 0 }
            ? device.FriendlyName
            : string.Format(CultureInfo.CurrentCulture, Strings.SnapshotAdapterNumbered, device.InterfaceIndex);

    public static string ToFormattedByteRate(this double? bytesPerSecond) =>
        bytesPerSecond is { } rate ? rate.ToFormattedByteRate() : Strings.CommonNotAvailable;

    public static string ToFormattedByteRate(this double bytesPerSecond)
    {
        string[] rateFormatters = ["B/s", "KB/s", "MB/s", "GB/s", "TB/s"];
        int index               = 0;
        double rate             = bytesPerSecond > 0.0 ? bytesPerSecond : 0.0;

        while (rate >= 1024.0 && index < rateFormatters.Length - 1) {
            index++;
            rate /= 1024.0;
        }

        return $"{rate:0.0} {rateFormatters[index]}";
    }

    public static string ToGpuLabel(this SystemSnapshot? snapshot, string componentId) =>
        FindGpu(snapshot, componentId) is { } gpu
            ? string.Format(CultureInfo.CurrentCulture, Strings.SnapshotGpuLabel, gpu.Description)
            : Strings.SnapshotGpu;

    public static string ToGpuMemoryAvailableFormattedBytes(this GpuMetrics metrics) =>
        metrics.AvailableGpuMemory.ToFormattedByteSize();

    public static string ToGpuMemoryCapacity(this GpuSpecs specs) =>
        specs.TotalGpuMemory.ToFormattedByteSize();

    public static string ToGpuMemoryPercentage(this GpuMetrics metrics) =>
        $"{metrics.ToGpuMemoryRatio():000.0%}";

    public static string ToGpuMemoryPercentage(this GpuDeviceMetrics device) =>
        $"{device.ToGpuMemoryRatio():000.0%}";

    public static double ToGpuMemoryRatio(this GpuMetrics metrics) =>
        metrics.TotalGpuMemory > 0
            ? 1.0 - (double)(metrics.AvailableGpuMemory) / (double)(metrics.TotalGpuMemory)
            : 0.0;

    public static double ToGpuMemoryRatio(this GpuDeviceMetrics device) =>
        UsedRatio(device.TotalGpuMemory, device.AvailableGpuMemory);

    public static string ToGpuMemoryRatioFormattedBytes(this GpuMetrics metrics) =>
        (metrics.TotalGpuMemory - metrics.AvailableGpuMemory).ToFormattedByteSize() + "/" +
         metrics.TotalGpuMemory.ToFormattedByteSize();

    public static string ToGpuMemoryRatioFormattedBytes(this GpuDeviceMetrics device) =>
        UsedOverTotalBytes(device.TotalGpuMemory, device.AvailableGpuMemory);

    public static string ToGpuName(this SystemSnapshot? snapshot, string componentId) =>
        FindGpu(snapshot, componentId) is { Description: { Length: > 0 } and not Constants.NotAvailable } gpu
            ? gpu.Description
            : string.Empty;

    public static string ToGpuPercentage(this GpuMetrics metrics) =>
        $"{metrics.GpuPercentTime:000.0%}";

    public static string ToGpuPercentage(this GpuDeviceMetrics device) =>
        $"{device.GpuPercentTime:000.0%}";

    public static string ToLinkSpeed(this ulong bitsPerSecond)
    {
        if (bitsPerSecond == 0) {
            return Constants.NotAvailable;
        }

        string[] units = ["bps", "Kbps", "Mbps", "Gbps", "Tbps"];
        int      index = 0;
        double   rate  = bitsPerSecond;

        while (rate >= 1000.0 && index < units.Length - 1) {
            index++;
            rate /= 1000.0;
        }

        return index == 0 ? $"{rate:0} {units[index]}" : $"{rate:0.#} {units[index]}";
    }

    public static string ToMemoryAvailableFormattedBytes(this MemoryMetrics metrics) =>
        metrics.AvailablePhysical.ToFormattedByteSize();

    public static string ToMemoryCapacity(this MemoryDevice memoryDevice) =>
        $"{memoryDevice.SizeInMegabytes / 1024.0:F2} GB";

    public static string ToMemoryCapacity(this ref uint sizeInMegabytes) =>
        $"{sizeInMegabytes / 1024.0:F2} GB";

    public static string ToMemoryConfiguredSpeed(this ref ushort speedInMhz) =>
        $"{speedInMhz} MT/s";

    public static string ToMemoryPercentage(this MemoryMetrics metrics) =>
        $"{metrics.ToMemoryRatio():000.0%}";

    public static double ToMemoryRatio(this MemoryMetrics metrics) =>
        metrics.TotalPhysical > 0
            ? 1.0 - (double)(metrics.AvailablePhysical) / (double)(metrics.TotalPhysical)
            : 0.0;

    public static string ToMemoryRatioFormattedBytes(this MemoryMetrics metrics) =>
        (metrics.TotalPhysical - metrics.AvailablePhysical).ToFormattedByteSize() + "/" +
         metrics.TotalPhysical.ToFormattedByteSize();

    public static string ToMemorySpeed(this ref ushort speedInMhz) =>
        $"{speedInMhz} MT/s";

    public static string ToNetworkPacketCount(this ulong packets) =>
        packets.ToString("N0");

    public static string ToNetworkPacketRate(this double packetsPerSecond) =>
        $"{Math.Max(0.0, packetsPerSecond):N0}/s";

    public static string ToNetworkReceiveRate(this NetworkMetrics metrics) =>
        metrics.ReceiveBytesPerSecond.ToFormattedByteRate();

    public static string ToNetworkReceiveRate(this NetworkDeviceMetrics device) =>
        device.ReceiveBytesPerSecond.ToFormattedByteRate();

    public static string ToNetworkSendRate(this NetworkMetrics metrics) =>
        metrics.SendBytesPerSecond.ToFormattedByteRate();

    public static string ToNetworkSendRate(this NetworkDeviceMetrics device) =>
        device.SendBytesPerSecond.ToFormattedByteRate();

    public static double ToNetworkThroughputBytesPerSecond(this NetworkMetrics metrics) =>
        metrics.SendBytesPerSecond + metrics.ReceiveBytesPerSecond;

    public static double ToNetworkThroughputBytesPerSecond(this NetworkDeviceMetrics device) =>
        device.SendBytesPerSecond + device.ReceiveBytesPerSecond;

    public static string ToPageFileMemoryAvailableFormattedBytes(this MemoryMetrics metrics) =>
        metrics.AvailablePageFile.ToFormattedByteSize();

    public static string ToPageFileMemoryPercentage(this MemoryMetrics metrics) =>
        $"{metrics.ToPageFileMemoryRatio():000.0%}";

    public static double ToPageFileMemoryRatio(this MemoryMetrics metrics) =>
        metrics.TotalPageFile > 0
            ? 1.0 - (double)(metrics.AvailablePageFile) / (double)(metrics.TotalPageFile)
            : 0.0;

    public static string ToPageFileMemoryRatioFormattedBytes(this MemoryMetrics metrics) =>
        (metrics.TotalPageFile - metrics.AvailablePageFile).ToFormattedByteSize() + "/" +
         metrics.TotalPageFile.ToFormattedByteSize();

    public static string ToPreferredIPv4Address(this NetworkSpecs specs)
    {
        const string Ethernet = "Ethernet";
        const string Wireless = "Wi-Fi";

        return FirstIPv4Address(specs, Ethernet)
            ?? FirstIPv4Address(specs, Wireless)
            ?? string.Empty;
    }

    public static string ToSharedGpuMemoryAvailableFormattedBytes(this GpuMetrics metrics) =>
        metrics.AvailableSharedGpuMemory.ToFormattedByteSize();

    public static string ToSharedGpuMemoryCapacity(this GpuMetrics metrics) =>
        metrics.TotalSharedGpuMemory.ToFormattedByteSize();

    public static string ToSharedGpuMemoryPercentage(this GpuMetrics metrics) =>
        $"{metrics.ToSharedGpuMemoryRatio():000.0%}";

    public static double ToSharedGpuMemoryRatio(this GpuMetrics metrics) =>
        metrics.TotalSharedGpuMemory > 0
            ? 1.0 - (double)(metrics.AvailableSharedGpuMemory) / (double)(metrics.TotalSharedGpuMemory)
            : 0.0;

    public static double ToSharedGpuMemoryRatio(this GpuDeviceMetrics device) =>
        UsedRatio(device.TotalSharedGpuMemory, device.AvailableSharedGpuMemory);

    public static string ToSharedGpuMemoryRatioFormattedBytes(this GpuMetrics metrics) =>
        (metrics.TotalSharedGpuMemory - metrics.AvailableSharedGpuMemory).ToFormattedByteSize() + "/" +
         metrics.TotalSharedGpuMemory.ToFormattedByteSize();

    public static string ToSharedGpuMemoryRatioFormattedBytes(this GpuDeviceMetrics device) =>
        UsedOverTotalBytes(device.TotalSharedGpuMemory, device.AvailableSharedGpuMemory);

    private static string UsedOverTotalBytes(long total, long available) =>
        (total - available).ToFormattedByteSize() + "/" + total.ToFormattedByteSize();

    private static double UsedRatio(long total, long available) =>
        total > 0 ? 1.0 - (double)available / total : 0.0;
}
