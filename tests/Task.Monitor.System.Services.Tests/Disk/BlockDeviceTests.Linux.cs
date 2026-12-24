#if __LINUX__
using System.Text;
using Task.Monitor.System.Services.Common;
using Task.Monitor.System.Services.Disk;
using Xunit.Abstractions;

namespace Task.Monitor.System.Services.Tests.Disk;

public sealed class BlockDeviceTests(ITestOutputHelper output)
{
    private const string NvmeLine = "259       0 nvme0n1 1167329 397543 104063034 286116 2189876 1356802 191812906 2563442 0 1440236 2852474 0 0 0 0 179232 2916";

    [Fact]
    public void Disk_Names_Sort_As_The_Kernel_Numbers_Them()
    {
        string[] names = ["sdaa", "nvme10n1", "sdb", "nvme2n1", "sdz", "nvme2n1p1", "sda", "mmcblk0"];

        Assert.Equal(
            ["sda", "sdb", "sdz", "nvme2n1", "nvme2n1p1", "nvme10n1", "sdaa", "mmcblk0"],
            names.Order(Comparer<string>.Create(DiskService.CompareDiskNames)));
    }

    [Theory]
    [InlineData("/sys/devices/pci0000:00/0000:00:1b.4/0000:e6:00.0/nvme/nvme0/nvme0n1", "0000:e6:00.0")]
    [InlineData("/sys/devices/pci0000:00/0000:00:14.0/usb2/2-1/2-1:1.0/host0/target0:0:0/0:0:0:0/block/sda", "0000:00:14.0")]
    [InlineData("/sys/devices/virtual/block/loop0", null)]
    public void FindPciAddress_Takes_The_Nearest_Pci_Device(string devicePath, string? expected) =>
        Assert.Equal(expected, DiskService.FindPciAddress(devicePath));

    [Fact]
    public void GetMountPoints_Falls_Back_To_The_Shortest_Subvolume_Mount()
    {
        MountEntry[] subvolumes = [
            new(
                0,
                33,
                "/@home",
                "/home",
                "btrfs",
                "/dev/sda2",
                false),
            new(
                0,
                33,
                "/@",
                "/",
                "btrfs",
                "/dev/sda2",
                false)
        ];

        Assert.Equal(["/"], DiskService.GetMountPoints(subvolumes));
    }

    [Fact]
    public void GetMountPoints_Leaves_Out_Bind_Mounts_Of_A_Folder()
    {
        MountEntry[] mounts = [
            new(
                259,
                2,
                "/",
                "/",
                "ext4",
                "/dev/nvme0n1p2",
                false),
            new(
                259,
                2,
                "/usr/share/hunspell",
                "/var/snap/firefox/common/host-hunspell",
                "ext4",
                "/dev/nvme0n1p2",
                true),
            new(
                259,
                2,
                "/",
                "/mnt/again",
                "ext4",
                "/dev/nvme0n1p2",
                false)
        ];

        Assert.Equal(["/", "/mnt/again"], DiskService.GetMountPoints(mounts));
    }

    [Theory]
    [InlineData("nvme0n1", "/sys/devices/pci0000:00/0000:00:1b.4/0000:e6:00.0/nvme/nvme0/nvme0n1", null, "NVMe")]
    [InlineData("sda", "/sys/devices/pci0000:00/0000:00:17.0/ata1/host0/target0:0:0/0:0:0:0/block/sda", null, "SATA")]
    [InlineData("sr0", "/sys/devices/pci0000:00/0000:00:17.0/ata2/host1/target1:0:0/1:0:0:0/block/sr0", null, "ATAPI")]
    [InlineData("sdb", "/sys/devices/pci0000:00/0000:00:14.0/usb2/2-1/2-1:1.0/host2/target2:0:0/2:0:0:0/block/sdb", null, "USB")]
    [InlineData("sdc", "/sys/devices/pci0000:00/0000:00:01.0/0000:01:00.0/host3/target3:0:0/3:0:0:0/block/sdc", null, "SCSI")]
    [InlineData("mmcblk0", "/sys/devices/pci0000:00/0000:00:1c.0/0000:02:00.0/rtsx_pci_sdmmc.0/mmc_host/mmc0/mmc0:0001/block/mmcblk0", "SD", "SD")]
    [InlineData("mmcblk1", "/sys/devices/platform/soc/7e300000.mmc/mmc_host/mmc1/mmc1:0001/block/mmcblk1", "MMC", "MMC")]
    [InlineData("vda", "/sys/devices/pci0000:00/0000:00:04.0/virtio1/block/vda", null, "Virtual")]
    [InlineData("xvda", "/sys/devices/vbd-51712/block/xvda", null, "Virtual")]
    [InlineData("pmem0", "/sys/devices/LNXSYSTM:00/ndbus0/region0/namespace0.0/block/pmem0", null, null)]
    public void ParseBusType_Reads_The_Path_To_The_Disk(
        string  name,
        string  devicePath,
        string? mmcType,
        string? expected) =>
        Assert.Equal(expected, DiskService.ParseBusType(name, devicePath, mmcType));

    [Theory]
    [InlineData("NVMe", false, 1L, "SSD")]
    [InlineData("SATA", true, 1L, "Removable")]
    [InlineData("SATA", false, 0L, "SSD")]
    [InlineData("SATA", false, 1L, "HDD")]
    [InlineData("SCSI", false, 1L, "HDD")]
    [InlineData("USB", false, 1L, "N/A")]
    [InlineData("USB", false, 0L, "SSD")]
    [InlineData("Virtual", false, 1L, "N/A")]
    [InlineData("SATA", false, null, "N/A")]
    public void ParseMediaType_Trusts_Rotational_Only_On_Sata_And_Scsi(
        string busType,
        bool   isRemovable,
        long?  rotational,
        string expected) =>
        Assert.Equal(expected, DiskService.ParseMediaType(busType, isRemovable, rotational));

    [Fact]
    public void The_Root_Volume_Is_Listed()
    {
        ServiceController controller = new() { Delay = WorkerService.MinimumDelayInMilliseconds };
        using SnapshotRecorder snapshots = new(controller);

        controller.AddService(new DiskService { Delay = WorkerService.MinimumDelayInMilliseconds });
        controller.Start();

        SystemSnapshot? latest = snapshots.WaitForUpdates(snapshot => snapshot.Disk, count: 1);
        controller.Stop();

        DiskSpecs specs = Assert.IsType<DiskInfo>(latest?.Disk).Specs;

        foreach (DiskDevice device in specs.Devices) {
            output.WriteLine(
                $"disk {device.Index}: {device.Manufacturer} | {device.Model} | {device.SerialNumber} | {device.FirmwareRevision} | " +
                $"{device.BusType} | {device.MediaType} | removable {device.IsRemovable} | {device.Capacity}");

            foreach (DiskVolume volume in device.Volumes) {
                output.WriteLine(
                    $"  {volume.VolumeName} {string.Join(" ", volume.MountPoints)} '{volume.Label}' {volume.FileSystem} " +
                    $"{volume.DriveType} {volume.AvailableFreeSpace}/{volume.FormattedCapacity}");
            }
        }

        foreach (DiskVolume volume in specs.UnattachedVolumes) {
            output.WriteLine($"unattached: {volume.VolumeName} {string.Join(" ", volume.MountPoints)} {volume.FileSystem}");
        }

        // A container's root is an overlay, not a disk; then there's nothing more to check.
        if (MountInfo.Find(MountInfo.Read(), "/") is not { } root || !MountInfo.IsDiskSource(root.Source)) {
            return;
        }

        DiskVolume rootVolume = Assert.Single(
            specs.Devices.SelectMany(device => device.Volumes).Concat(specs.UnattachedVolumes),
            volume => volume.MountPoints.Contains("/"));

        Assert.True(rootVolume.IsReady);
        Assert.InRange(rootVolume.AvailableFreeSpace, 0, rootVolume.FormattedCapacity);
        Assert.Equal(specs.Devices.Select((_, index) => index), specs.Devices.Select(device => device.Index));
    }

    [Fact]
    public void TryParseDiskStatsLine_Reads_A_Kernel_Without_Discard_Counters()
    {
        string line = "   8       0 sda 100 0 800 50 200 0 1600 70 0 90 120";

        Assert.True(DiskService.TryParseDiskStatsLine(Encoding.ASCII.GetBytes(line), out _, out DiskCounters counters));

        Assert.Equal(new DiskCounters(
            800,
            1600,
            300,
            120,
            90,
            120), counters);
    }

    [Fact]
    public void TryParseDiskStatsLine_Reads_The_Counters()
    {
        Assert.True(DiskService.TryParseDiskStatsLine(Encoding.ASCII.GetBytes(NvmeLine), out ReadOnlySpan<byte> name, out DiskCounters counters));

        Assert.Equal("nvme0n1", Encoding.ASCII.GetString(name));

        Assert.Equal(new DiskCounters(
            104063034,
            191812906,
            1167329 + 2189876,
            286116 + 2563442,
            1440236,
            2852474), counters);
    }

    [Theory]
    [InlineData("")]
    [InlineData("8 0 sda 100 0 800")]
    [InlineData("8 0 sda 100 0 800 50 200 0 1600 70 0 90 x")]
    public void TryParseDiskStatsLine_Rejects_A_Short_Or_Bad_Line(string line) =>
        Assert.False(DiskService.TryParseDiskStatsLine(Encoding.ASCII.GetBytes(line), out _, out _));
}
#endif
