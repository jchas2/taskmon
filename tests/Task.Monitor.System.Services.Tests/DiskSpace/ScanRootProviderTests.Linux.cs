#if __LINUX__
using Task.Monitor.System.Services.Common;
using Task.Monitor.System.Services.DiskSpace;

namespace Task.Monitor.System.Services.Tests.DiskSpace;

public sealed partial class ScanRootProviderTests
{
    private static readonly List<MountEntry> Mounts = MountInfo.Parse([
        "29 1 259:2 / / rw,relatime shared:1 - ext4 /dev/nvme0n1p2 rw",
        "30 29 259:1 / /boot/efi rw,relatime shared:2 - vfat /dev/nvme0n1p1 rw",
        "31 29 7:0 / /snap/bare/5 ro,nodev,relatime shared:6 - squashfs /dev/loop0 ro",
        "32 29 0:25 / /run rw,nosuid,nodev shared:7 - tmpfs tmpfs rw",
        "33 29 0:22 / /proc rw,nosuid,nodev shared:8 - proc proc rw",
        "34 29 0:50 / /mnt/share rw,relatime shared:9 - nfs4 server:/export rw",
        "35 29 0:51 / /tank rw shared:10 - zfs tank rw",
        "36 29 0:52 / /home/user/remote rw shared:11 - fuse.sshfs user@host: rw",
        "37 29 0:53 / /run/user/1000/doc rw shared:12 - fuse.portal portal rw"
    ]);

    [Fact]
    public void GetCandidates_Lists_The_Root_And_No_Snaps()
    {
        IReadOnlyList<string> candidates = ScanRootProvider.GetCandidates();

        Assert.Contains("/", candidates);
        Assert.DoesNotContain(candidates, path => path.StartsWith("/snap/", StringComparison.Ordinal));
        Assert.DoesNotContain(candidates, path => path.StartsWith("/proc", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("/snap/bare/5")]
    [InlineData("/run")]
    [InlineData("/proc")]
    [InlineData("/run/user/1000/doc")]
    public void IsHidden_Hides_Snaps_And_Kernel_And_Memory_Mounts(string rootPath) =>
        Assert.True(ScanRootProvider.IsHidden(Mounts, rootPath));

    [Theory]
    [InlineData("/")]
    [InlineData("/boot/efi")]
    [InlineData("/mnt/share")]
    [InlineData("/tank")]
    [InlineData("/home/user/remote")]
    [InlineData("/not/a/mount")]
    public void IsHidden_Shows_Disks_And_Shares(string rootPath) =>
        Assert.False(ScanRootProvider.IsHidden(Mounts, rootPath));
}
#endif
