#if __LINUX__
using Task.Monitor.System.Services.Health;

namespace Task.Monitor.System.Services.Tests.Health;

public sealed class HealthServiceVolumesTests
{
    private const string RootRw  = "29 1 259:2 / / rw,relatime shared:1 - ext4 /dev/nvme0n1p2 rw,errors=remount-ro";
    private const string SnapRo  = "31 29 7:0 / /snap/bare/5 ro,nodev,relatime shared:6 - squashfs /dev/loop0 ro";
    private const string SpaceRo = @"40 29 8:17 / /media/user/My\040Disk ro,nosuid,nodev shared:9 - vfat /dev/sdb1 ro";

    [Fact]
    public void An_Escaped_Space_In_The_Mount_Point_Matches() =>
        Assert.True(HealthService.IsReadOnlyMount([RootRw, SpaceRo], "/media/user/My Disk"));

    [Fact]
    public void A_Later_Mount_On_The_Same_Point_Wins()
    {
        string remountedRw = "45 29 8:17 / /snap/bare/5 rw,relatime shared:12 - ext4 /dev/sdb2 rw";

        Assert.False(HealthService.IsReadOnlyMount([SnapRo, remountedRw], "/snap/bare/5"));
    }

    [Fact]
    public void A_Mount_Point_Not_In_The_Table_Is_Not_Read_Only() =>
        Assert.False(HealthService.IsReadOnlyMount([RootRw, SnapRo], "/no/such/mount"));

    [Fact]
    public void A_Path_That_Does_Not_Exist_Is_Not_Read_Only() =>
        Assert.False(HealthService.IsReadOnlyVolume("/no/such/volume"));

    [Fact]
    public void A_Read_Only_Snap_Mount_Is_Read_Only() =>
        Assert.True(HealthService.IsReadOnlyMount([RootRw, SnapRo], "/snap/bare/5"));

    [Fact]
    public void A_Read_Write_Root_Is_Not_Read_Only() =>
        Assert.False(HealthService.IsReadOnlyMount([RootRw, SnapRo], "/"));

    [Fact]
    public void A_Trailing_Slash_On_The_Volume_Name_Matches() =>
        Assert.True(HealthService.IsReadOnlyMount([RootRw, SnapRo], "/snap/bare/5/"));

    [Fact]
    public void The_Root_Volume_Is_Listed_As_A_System_Volume()
    {
        HealthVolume root = Assert.Single(HealthService.ReadVolumes(), volume => volume.Name == "/");

        Assert.True(root.IsSystem);
    }
}
#endif
