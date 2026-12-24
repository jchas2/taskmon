#if __LINUX__
using System.Diagnostics;
using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.Disk;

public partial class DiskService
{
    private const string AtaVendor     = "ATA";
    private const string SysClassBlock = "/sys/class/block";
    private const string SysDevBlock   = "/sys/dev/block";

    private static void ApplyIdentity(
        DiskDevice                 device,
        string                     sysPath,
        string                     devicePath,
        Dictionary<string, string> udev)
    {
        string hardware = Path.Combine(sysPath, "device");

        device.Model = UdevData.GetText(udev, "ID_MODEL") ??
            SysFs.ReadText(Path.Combine(hardware, "model")) ??
            SysFs.ReadText(Path.Combine(hardware, "name")) ??
            device.Model;

        device.SerialNumber = UdevData.GetText(udev, "ID_SERIAL_SHORT") ??
            SysFs.ReadText(Path.Combine(hardware, "serial")) ??
            device.SerialNumber;

        device.FirmwareRevision = UdevData.GetText(udev, "ID_REVISION") ??
            SysFs.ReadText(Path.Combine(hardware, "firmware_rev")) ??
            SysFs.ReadText(Path.Combine(hardware, "rev")) ??
            device.FirmwareRevision;

        // SATA disks behind the kernel's SCSI layer give their vendor as "ATA". An NVMe disk is
        // the PCI device itself, so the hardware database names its maker.
        device.Manufacturer = NamedVendor(UdevData.GetText(udev, "ID_VENDOR")) ??
            NamedVendor(SysFs.ReadText(Path.Combine(hardware, "vendor"))) ??
            (device.BusType == "NVMe" && FindPciAddress(devicePath) is { } address
                ? UdevData.GetText(UdevData.Read("+pci:" + address), "ID_VENDOR_FROM_DATABASE")
                : null) ??
            device.Manufacturer;
    }

    private static void CollectDisks(
        string                                  sysPath,
        IReadOnlyDictionary<string, DiskDevice> disks,
        HashSet<DiskDevice>                     found,
        int                                     depth = 0)
    {
        const int MaxDepth = 8;
        string name = Path.GetFileName(sysPath);

        if (disks.TryGetValue(name, out DiskDevice? disk)) {
            found.Add(disk);
            return;
        }

        if (depth >= MaxDepth) {
            return;
        }

        if (File.Exists(Path.Combine(sysPath, "partition")) && 
            Path.GetDirectoryName(sysPath) is { } parent) {
            
            CollectDisks(
                parent,
                disks,
                found,
                depth + 1);

            return;
        }

        string slaves = Path.Combine(sysPath, "slaves");

        if (!Directory.Exists(slaves)) {
            return;
        }

        foreach (string slave in Directory.EnumerateFileSystemEntries(slaves)) {
            if (SysFs.ResolveLink(slave) is { } slavePath) {
                CollectDisks(
                    slavePath,
                    disks,
                    found,
                    depth + 1);
            }
        }
    }

    private Dictionary<string, DiskDevice> EnumerateDiskDevices(DiskSpecs specs)
    {
        Dictionary<string, DiskDevice> disks = new(StringComparer.Ordinal);
        string[]                       names;

        try {
            names = Directory.EnumerateFileSystemEntries(SysBlock).Select(Path.GetFileName).OfType<string>().ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            Trace.WriteLine($"{nameof(DiskService)}: {SysBlock} FAILED {ex.Message}");
            return disks;
        }

        List<(string Name, DiskDevice Device, bool IsExternal)> found = [];

        foreach (string name in names) {
            if (IsPhysicalDisk(name)) {
                DiskDevice device = ReadDiskDevice(name);
                found.Add((name, device, device.IsRemovable || device.BusType == "USB"));
            }
        }

        // Order by disks inside the machine first, so plugging in a USB disk doesn't renumber them.
        found.Sort((left, right) => left.IsExternal != right.IsExternal
            ? left.IsExternal.CompareTo(right.IsExternal)
            : CompareDiskNames(left.Name, right.Name));

        diskIndexes.Clear();

        foreach ((string name, DiskDevice device, _) in found) {
            device.Index      = specs.Devices.Count;
            diskIndexes[name] = device.Index;
            disks[name]       = device;
            specs.Devices.Add(device);
        }

        Trace.WriteLine($"{nameof(DiskService)}: {SysBlock} OK, {names.Length} block devices, {specs.Devices.Count} physical");

        return disks;
    }

    private static void EnumerateVolumes(DiskSpecs specs, IReadOnlyDictionary<string, DiskDevice> disks)
    {
        List<MountEntry> mounts = MountInfo.Read();

        // One volume per block device, in the order it was first mounted.
        Dictionary<string, List<MountEntry>> mountsByDevice = new(StringComparer.Ordinal);

        foreach (MountEntry mount in mounts) {
            if (MountInfo.IsDiskSource(mount.Source) && ResolveBlockDevice(mount) is { } sysPath) {
                if (!mountsByDevice.TryGetValue(sysPath, out List<MountEntry>? deviceMounts)) {
                    mountsByDevice[sysPath] = deviceMounts = [];
                }

                deviceMounts.Add(mount);
            }
        }

        foreach ((string sysPath, List<MountEntry> deviceMounts) in mountsByDevice) {
            HashSet<DiskDevice> onDisks = [];
            CollectDisks(sysPath, disks, onDisks);

            DiskVolume volume = ReadVolume(sysPath, deviceMounts, onDisks);

            foreach (DiskDevice disk in onDisks.OrderBy(disk => disk.Index)) {
                disk.Volumes.Add(volume);
            }

            if (onDisks.Count == 0) {
                specs.UnattachedVolumes.Add(volume);
            }
        }

        Trace.WriteLine($"{nameof(DiskService)}: {MountInfo.MountInfoPath} OK, {mounts.Count} mounts, {mountsByDevice.Count} volumes");
    }

    internal static string? FindPciAddress(string devicePath)
    {
        // The PCI address ("0000:e6:00.0") of the device nearest the end of a /sys/devices path.
        string[] parts = devicePath.Split('/');

        for (int i = parts.Length - 1; i >= 0; i--) {
            if (parts[i] is { Length: 12 } part && part[4] == ':' && part[7] == ':' && part[10] == '.') {
                return part;
            }
        }

        return null;
    }

    internal static string[] GetMountPoints(IReadOnlyList<MountEntry> mounts)
    {
        // Mounts whose root is the file system's own root, so a bind mount of one of its folders
        // isn't listed as another place it is mounted. A btrfs file system may only have subvolumes
        // mounted; then the shortest mount point stands for it.
        string[] whole = mounts
            .Where(mount => mount.Root == "/")
            .Select(mount => mount.MountPoint)
            .Distinct()
            .ToArray();

        return whole.Length > 0
            ? whole
            : [mounts.
                Select(mount => mount.MountPoint)
                .OrderBy(mountPoint => mountPoint.Length)
                .First()];
    }

    private static string? NamedVendor(string? vendor) => vendor is null or AtaVendor 
        ? null 
        : vendor;

    private void OnStartDiskSpecs(DiskSpecs specs)
    {
        Dictionary<string, DiskDevice> disks = EnumerateDiskDevices(specs);

        EnumerateVolumes(specs, disks);
        OnDiskSpecsBuilt();
    }

    internal static string? ParseBusType(string name, string devicePath, string? mmcType) =>
        devicePath switch {
            _ when devicePath.Contains("/usb", StringComparison.Ordinal)       => "USB",
            _ when name.StartsWith("nvme", StringComparison.Ordinal)           => "NVMe",
            _ when devicePath.Contains("/mmc_host/", StringComparison.Ordinal) => mmcType is "SD" ? "SD" : "MMC",
            _ when devicePath.Contains("/virtio", StringComparison.Ordinal)    => "Virtual",
            _ when devicePath.Contains("/vbd-", StringComparison.Ordinal)      => "Virtual",
            _ when devicePath.Contains("/ata", StringComparison.Ordinal)       => name.StartsWith("sr", StringComparison.Ordinal) ? "ATAPI" : "SATA",
            _ when devicePath.Contains("/host", StringComparison.Ordinal)      => "SCSI",
                                                                             _ => null
        };

    // The kernel marks SCSI disks rotational unless they say otherwise, which USB bridges and
    // virtual disks rarely do, so only SATA and SCSI disks count as HDDs.
    internal static string ParseMediaType(string busType, bool isRemovable, long? rotational) =>
        busType switch {
            "NVMe"                                => "SSD",
            _ when isRemovable                    => "Removable",
            _ when rotational == 0                => "SSD",
            "SATA" or "SCSI" when rotational == 1 => "HDD",
                                                _ => Constants.NotAvailable
        };

    private static DiskDevice ReadDiskDevice(string name)
    {
        string sysPath    = Path.Combine(SysBlock, name);
        string devicePath = SysFs.ResolveLink(sysPath) ?? sysPath;
        string? mmcType   = SysFs.ReadText(Path.Combine(sysPath, "device", "type"));

        Dictionary<string, string> udev = SysFs.ReadText(Path.Combine(sysPath, "dev")) is { } numbers
            ? UdevData.Read("b" + numbers)
            : new(StringComparer.Ordinal);

        DiskDevice device = new();
        device.BusType     = ParseBusType(name, devicePath, mmcType) ?? device.BusType;
        device.IsRemovable = SysFs.ReadLong(Path.Combine(sysPath, "removable")) == 1 || device.BusType == "SD";
        device.Capacity    = (SysFs.ReadLong(Path.Combine(sysPath, "size")) ?? 0) * SectorBytes;
        device.MediaType   = ParseMediaType(device.BusType, device.IsRemovable, SysFs.ReadLong(Path.Combine(sysPath, "queue", "rotational")));

        ApplyIdentity(
            device,
            sysPath,
            devicePath,
            udev);

        return device;
    }

    private static DiskVolume ReadVolume(string sysPath, List<MountEntry> mounts, HashSet<DiskDevice> onDisks)
    {
        Dictionary<string, string> udev = SysFs.ReadText(Path.Combine(sysPath, "dev")) is { } numbers
            ? UdevData.Read("b" + numbers)
            : new(StringComparer.Ordinal);

        MountEntry first      = mounts[0];
        string     fileSystem = first.FileSystem;

        // NTFS and exFAT through FUSE mount as "fuseblk"; udev read the real type off the disk.
        if (fileSystem.StartsWith("fuse", StringComparison.Ordinal)) {
            fileSystem = UdevData.GetText(udev, "ID_FS_TYPE") ?? fileSystem;
        }

        DiskVolume volume = new();
        volume.VolumeName  = first.Source;
        volume.MountPoints = GetMountPoints(mounts);
        volume.Label       = UdevData.GetText(udev, "ID_FS_LABEL") ?? string.Empty;
        volume.FileSystem  = fileSystem;
        volume.DriveType   = Path.GetFileName(sysPath).StartsWith("sr", StringComparison.Ordinal)
            ? "CD-ROM"
            : onDisks.Any(disk => disk.IsRemovable) 
                ? "Removable" 
                : "Fixed";

        // statvfs on a local file system. Network file systems never get here, as it can hang on them.
        try {
            DriveInfo drive = new(volume.MountPoints[0]);

            volume.FormattedCapacity  = drive.TotalSize;
            volume.AvailableFreeSpace = drive.AvailableFreeSpace;
            volume.IsReady            = drive.TotalSize > 0;
            volume.UsedRatio          = drive.TotalSize > 0
                ? 1.0 - drive.AvailableFreeSpace / (double)drive.TotalSize
                : 0.0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) {
            volume.IsReady = false;
        }

        return volume;
    }

    private static string? ResolveBlockDevice(MountEntry mount)
    {
        // The device's folder under /sys/devices. The numbers in the mount table find it, except on
        // btrfs, which gives each mount numbers of its own; then the source's name does.
        if (mount.Major != 0 && SysFs.ResolveLink(Path.Combine(SysDevBlock, $"{mount.Major}:{mount.Minor}")) is { } byNumbers) {
            return byNumbers;
        }

        string kernelName = Path.GetFileName(SysFs.ResolveLink(mount.Source) ?? mount.Source);

        return SysFs.ResolveLink(Path.Combine(SysClassBlock, kernelName));
    }
}
#endif
