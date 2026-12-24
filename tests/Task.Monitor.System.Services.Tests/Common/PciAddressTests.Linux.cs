#if __LINUX__
using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.Tests.Common;

public sealed class PciAddressTests
{
    [Theory]
    [InlineData("/sys/devices/pci0000:00/0000:00:1b.4/0000:e6:00.0/nvme/nvme0/nvme0n1", "0000:e6:00.0")]
    [InlineData("/sys/devices/pci0000:00/0000:00:14.0/usb2/2-1/2-1:1.0/host0/target0:0:0/0:0:0:0/block/sda", "0000:00:14.0")]
    [InlineData("/sys/devices/virtual/block/loop0", null)]
    [InlineData("/sys/devices/platform/fde60000.gpu", null)]
    public void FindInPath_Takes_The_Nearest_Pci_Device(string devicePath, string? expected) =>
        Assert.Equal(expected, PciAddress.FindInPath(devicePath)?.ToString());

    [Fact]
    public void Nvml_And_Sysfs_Forms_Of_One_Address_Have_One_Luid()
    {
        Assert.True(PciAddress.TryParse("00000000:01:00.0", out PciAddress nvml));
        Assert.True(PciAddress.TryParse("0000:01:00.0", out PciAddress sysfs));

        Assert.Equal(sysfs.ToLuid(), nvml.ToLuid());
        Assert.Equal("0000:01:00.0", nvml.ToString());
    }

    // The kernel's devfn is device << 3 | function; the bus goes above it, then the domain.
    [Fact]
    public void ToLuid_Packs_The_Address_As_The_Kernel_Does() =>
        Assert.Equal(0x1_10_11L, new PciAddress(
            1,
            0x10,
            0x02,
            1).ToLuid());

    [Theory]
    [InlineData("")]
    [InlineData("pci0000:00")]
    [InlineData("0:0:0:0")]
    [InlineData("2-1:1.0")]
    [InlineData("0000:00:20.0")]
    [InlineData("0000:00:02.8")]
    [InlineData("0000:100:02.0")]
    public void TryParse_Rejects_What_Is_Not_A_Pci_Address(string text) =>
        Assert.False(PciAddress.TryParse(text, out _));
}
#endif
