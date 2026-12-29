#if __LINUX__
using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.Tests.Common;

public sealed class SysFsTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("taskmon-sysfs-").FullName;

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public void ListEntries_Is_Empty_For_A_Missing_Folder() =>
        Assert.Empty(SysFs.ListEntries(Path.Combine(root, "missing")));

    [Fact]
    public void ResolveLink_Gives_Null_For_A_Missing_Path() =>
        Assert.Null(SysFs.ResolveLink(Path.Combine(root, "missing", "device")));

    // As /sys/class/hwmon/hwmon0 -> ../../devices/.../hwmon0, whose device -> ../../nvme0: the
    // relative target is resolved against the folder the link is really in.
    [Fact]
    public void ResolveLink_Resolves_A_Relative_Link_Inside_A_Linked_Folder()
    {
        string chip = Directory.CreateDirectory(Path.Combine(
            root,
            "devices",
            "pci",
            "nvme",
            "nvme0",
            "hwmon0")).FullName;

        Directory.CreateDirectory(Path.Combine(root, "class", "hwmon"));
        Directory.CreateSymbolicLink(Path.Combine(chip, "device"), "..");

        Directory.CreateSymbolicLink(Path.Combine(
            root,
            "class",
            "hwmon",
            "hwmon0"), "../../devices/pci/nvme/nvme0/hwmon0");

        // The temp folder may itself be under a link.
        string expected = Path.Combine(
            SysFs.ResolveLink(root)!,
            "devices",
            "pci",
            "nvme",
            "nvme0");

        Assert.Equal(expected, SysFs.ResolveLink(Path.Combine(
            root,
            "class",
            "hwmon",
            "hwmon0",
            "device")));
    }
}
#endif
