#if __LINUX__
using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.Tests.Common;

public sealed class MountInfoTests
{
    private const string Root   = "29 1 259:2 / / rw,relatime shared:1 - ext4 /dev/nvme0n1p2 rw,errors=remount-ro";
    private const string Snap   = "31 29 7:0 / /snap/bare/5 ro,nodev,relatime shared:6 - squashfs /dev/loop0 ro";
    private const string Spaced = @"40 29 8:17 / /media/user/My\040Disk ro,nosuid,nodev shared:9 - vfat /dev/sdb1 ro";

    [Fact]
    public void A_Later_Mount_On_The_Same_Point_Hides_The_Earlier_One()
    {
        List<MountEntry> mounts = MountInfo.Parse([Snap, "45 29 8:18 / /snap/bare/5 rw - ext4 /dev/sdb2 rw"]);

        Assert.Equal("/dev/sdb2", MountInfo.Find(mounts, "/snap/bare/5")?.Source);
    }

    [Fact]
    public void A_Line_Without_The_Separator_Is_Skipped() =>
        Assert.False(MountInfo.TryParse("29 1 259:2 / / rw,relatime shared:1 ext4 /dev/nvme0n1p2 rw", out _));

    [Fact]
    public void A_Line_With_No_Optional_Fields_Parses()
    {
        Assert.True(MountInfo.TryParse("50 29 0:45 / /mnt rw - tmpfs tmpfs rw", out MountEntry mount));

        Assert.Equal("tmpfs", mount.FileSystem);
        Assert.Equal("tmpfs", mount.Source);
    }

    [Fact]
    public void Escaped_Characters_Are_Unescaped()
    {
        Assert.True(MountInfo.TryParse(Spaced, out MountEntry mount));

        Assert.Equal("/media/user/My Disk", mount.MountPoint);
    }

    [Fact]
    public void Every_Field_Is_Read()
    {
        Assert.True(MountInfo.TryParse(Root, out MountEntry mount));

        Assert.Equal(new MountEntry(
            259,
            2,
            "/",
            "/",
            "ext4",
            "/dev/nvme0n1p2",
            false), mount);
    }

    [Fact]
    public void Find_Ignores_A_Trailing_Slash() =>
        Assert.NotNull(MountInfo.Find(MountInfo.Parse([Root, Snap]), "/snap/bare/5/"));

    [Fact]
    public void Find_Returns_Null_For_A_Path_That_Is_Not_Mounted() =>
        Assert.Null(MountInfo.Find(MountInfo.Parse([Root, Snap]), "/no/such/mount"));

    [Theory]
    [InlineData("/dev/nvme0n1p2", true)]
    [InlineData("/dev/mapper/vg-root", true)]
    [InlineData("/dev/loop3", false)]
    [InlineData("/dev/zram0", false)]
    [InlineData("/dev/ram0", false)]
    [InlineData("tmpfs", false)]
    [InlineData("server:/export", false)]
    public void IsDiskSource_Takes_Block_Devices_That_Are_On_A_Disk(string source, bool expected) =>
        Assert.Equal(expected, MountInfo.IsDiskSource(source));

    [Fact]
    public void Read_Finds_The_Root_Mount() =>
        Assert.NotNull(MountInfo.Find(MountInfo.Read(), "/"));

    [Fact]
    public void The_Read_Only_Option_Is_Found() =>
        Assert.True(MountInfo.Find(MountInfo.Parse([Root, Snap]), "/snap/bare/5")?.IsReadOnly);

    [Theory]
    [InlineData(@"no\escapes", @"no\escapes")]
    [InlineData(@"tab\011here", "tab\there")]
    [InlineData(@"back\134slash", @"back\slash")]
    [InlineData(@"not\999octal", @"not\999octal")]
    [InlineData(@"cut\04", @"cut\04")]
    public void Unescape_Decodes_Three_Octal_Digits(string field, string expected) =>
        Assert.Equal(expected, MountInfo.Unescape(field));
}
#endif
