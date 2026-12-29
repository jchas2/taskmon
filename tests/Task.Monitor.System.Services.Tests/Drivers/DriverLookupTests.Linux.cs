#if __LINUX__
using Task.Monitor.System.Services.Drivers;
using Task.Monitor.Tests.Common;
using Xunit.Abstractions;

namespace Task.Monitor.System.Services.Tests.Drivers;

public sealed partial class DriverLookupTests(ITestOutputHelper output)
{
    private const string Release = "7.4.0-1-generic";

    [Theory]
    [InlineData("Jane Doe <jane@example.com>", "Jane Doe")]
    [InlineData("NVIDIA Corporation",          "NVIDIA Corporation")]
    [InlineData("<someone@example.com>",       null)]
    [InlineData(null,                          null)]
    public void AuthorName_Leaves_Out_The_Email(string? author, string? expected) =>
        Assert.Equal(expected, DriverLookup.AuthorName(author));

    [Fact]
    public void BuildDrivers_Describes_Loaded_And_Built_In_Modules()
    {
        DriverLookup.StartRules rules = new(new HashSet<string> { "msr" }, new HashSet<string> { "nouveau" });

        List<DriverInfo> drivers = DriverLookup.BuildDrivers(
            [
                new DriverLookup.LoadedModule("nvme", 61440, DriverStatus.Loaded),
                new DriverLookup.LoadedModule("msr", 12288, DriverStatus.Loaded),
                new DriverLookup.LoadedModule("nvidia", 9_000_000, DriverStatus.StartPending),
                new DriverLookup.LoadedModule("nouveau", 3_000_000, DriverStatus.Loaded)
            ],
            new Dictionary<string, DriverLookup.ModuleInfo> {
                ["nvme"]   = new(
                    "/lib/modules/x/nvme.ko",
                    "NVM Express device driver",
                    "Jane Doe <jane@example.com>",
                    "1.0",
                    InTree: true),
                ["msr"]    = new(
                    "/lib/modules/x/msr.ko",
                    "x86 generic MSR driver",
                    null,
                    null,
                    InTree: true),
                ["nvidia"] = new(
                    "/lib/modules/x/updates/dkms/nvidia.ko",
                    null,
                    "NVIDIA Corporation",
                    null,
                    InTree: false)
            },
            ["ext4"],
            new Dictionary<string, DriverLookup.ModuleInfo> {
                ["ext4"] = new(
                    null,
                    "Fourth Extended Filesystem",
                    null,
                    null,
                    InTree: true)
            },
            rules,
            Release);

        DriverInfo nvme = drivers[0];

        Assert.Equal(("nvme", "nvme", "NVM Express device driver"), (nvme.Name, nvme.DisplayName, nvme.Description));
        Assert.Equal(("1.0", DriverLookup.KernelPublisher, "/lib/modules/x/nvme.ko"), (nvme.Version, nvme.Publisher, nvme.ImagePath));
        Assert.Equal((DriverStatus.Loaded, DriverStartType.OnDemand), (nvme.Status, nvme.StartType));

        // A module in the kernel's tree without a version of its own carries the kernel's.
        Assert.Equal((Release, DriverStartType.SystemStart), (drivers[1].Version, drivers[1].StartType));

        // An out-of-tree module gives its author, and no version unless it has one.
        Assert.Equal(("NVIDIA Corporation", (string?)null, DriverStatus.StartPending), (drivers[2].Publisher, drivers[2].Version, drivers[2].Status));

        // modinfo couldn't describe it.
        Assert.Equal(((string?)null, (string?)null, (string?)null, DriverStartType.Disabled), (drivers[3].Description, drivers[3].Publisher, drivers[3].Version, drivers[3].StartType));

        DriverInfo ext4 = drivers[4];

        Assert.Equal(("ext4", "Fourth Extended Filesystem", (string?)null), (ext4.Name, ext4.Description, ext4.ImagePath));
        Assert.Equal((DriverStatus.Loaded, DriverStartType.BootStart), (ext4.Status, ext4.StartType));
        Assert.Equal((Release, DriverLookup.KernelPublisher), (ext4.Version, ext4.Publisher));
    }

    [SkippableFact]
    public void GetDrivers_Lists_This_Machines_Loaded_And_Built_In_Modules()
    {
        List<string>     notes   = [];
        List<DriverInfo> drivers = DriverLookup.GetDrivers(notes);

        notes.ForEach(output.WriteLine);

        int loaded = File.ReadAllLines("/proc/modules").Length;

        Assert.Equal(loaded, drivers.Count(driver => driver.StartType != DriverStartType.BootStart));
        Assert.All(drivers.Where(driver => driver.StartType == DriverStartType.BootStart), driver => Assert.Null(driver.ImagePath));

        Skip.If(loaded == 0 || (!File.Exists("/usr/sbin/modinfo") && !File.Exists("/sbin/modinfo")), "no loaded modules, or no modinfo");
        Assert.Contains(drivers, driver => driver.Description is { Length: > 0 } && driver.ImagePath?.Contains(".ko") == true);
    }

    [Theory]
    [InlineData("kernel/fs/ext4/ext4.ko",                       "ext4")]
    [InlineData("kernel/arch/x86/events/intel/intel-uncore.ko", "intel_uncore")]
    [InlineData("kernel/sound/pci/hda/snd-hda-intel.ko.zst",    "snd_hda_intel")]
    public void NameFromFile_Spells_The_Name_As_The_Kernel_Does(string path, string expected) =>
        Assert.Equal(expected, DriverLookup.NameFromFile(path));

    [Fact]
    public void ParseBuiltinList_Gives_Each_Module_Name() =>
        Assert.Equal(
            ["intel_uncore", "iosf_mbi"],
            DriverLookup.ParseBuiltinList("kernel/arch/x86/events/intel/intel-uncore.ko\nkernel/arch/x86/platform/intel/iosf_mbi.ko\n"));

    [Fact]
    public void ParseBuiltinModinfo_Keeps_The_First_Of_Each_Field()
    {
        string text = string.Join(
            '\0',
            "intel_uncore.description=Support for Intel uncore performance events",
            "intel_uncore.license=GPL",
            "ext4.author=Remy Card, Stephen Tweedie, Andrew Morton, Andreas Dilger, Theodore Ts'o and others",
            "ext4.description=Fourth Extended Filesystem",
            "ext4.description=A second one",
            "no_dot_or_equals",
            "") + '\0';

        Dictionary<string, DriverLookup.ModuleInfo> modules = DriverLookup.ParseBuiltinModinfo(text);

        Assert.Equal(2, modules.Count);
        Assert.Equal("Support for Intel uncore performance events", modules["intel_uncore"].Description);
        Assert.Equal("Fourth Extended Filesystem", modules["ext4"].Description);
        Assert.StartsWith("Remy Card", modules["ext4"].Author);
        Assert.True(modules["ext4"].InTree);
    }

    [Fact]
    public void ParseModinfo_Starts_A_Module_At_Each_Filename()
    {
        const string text =
            "filename:       /lib/modules/7.4.0/kernel/sound/core/seq/snd-seq-dummy.ko\n" +
            "description:    ALSA sequencer MIDI-through client\n" +
            "author:         Jane Doe <jane@example.com>\n" +
            "author:         A second author\n" +
            "parm:           ports:number of ports to be created (int)\n" +
            "intree:         Y\n" +
            "name:           snd_seq_dummy\n" +
            "filename:       /lib/modules/7.4.0/updates/dkms/nvidia.ko.zst\n" +
            "version:        580.95.05\n" +
            "author:         NVIDIA Corporation\n" +
            "name:           nvidia\n" +
            "filename:       (builtin)\n" +
            "name:           unix\n";

        Dictionary<string, DriverLookup.ModuleInfo> modules = DriverLookup.ParseModinfo(text);

        Assert.Equal(["snd_seq_dummy", "nvidia", "unix"], modules.Keys);

        Assert.Equal(
            new DriverLookup.ModuleInfo(
                "/lib/modules/7.4.0/kernel/sound/core/seq/snd-seq-dummy.ko",
                "ALSA sequencer MIDI-through client",
                "Jane Doe <jane@example.com>",
                null,
                InTree: true),
            modules["snd_seq_dummy"]);

        Assert.Equal(("580.95.05", false), (modules["nvidia"].Version, modules["nvidia"].InTree));
        Assert.Null(modules["unix"].FileName);
    }

    [Fact]
    public void ParseProcModules_Reads_Each_Modules_Name_Size_And_State()
    {
        const string text =
            "snd_seq_dummy 16384 0 - Live 0x0000000000000000\n" +
            "nvidia 9000000 1 - Loading 0x0000000000000000\n" +
            "usb_storage 86016 0 - Unloading 0x0000000000000000\n" +
            "too few fields\n";

        Assert.Equal(
            [
                new DriverLookup.LoadedModule("snd_seq_dummy", 16384, DriverStatus.Loaded),
                new DriverLookup.LoadedModule("nvidia", 9000000, DriverStatus.StartPending),
                new DriverLookup.LoadedModule("usb_storage", 86016, DriverStatus.StopPending)
            ],
            DriverLookup.ParseProcModules(text));
    }

    [Fact]
    public void ReadStartRules_Reads_The_Boot_Lists_Blacklists_And_Kernel_Options()
    {
        using FileCleanupHelper cleanupHelper = new();
        string root = cleanupHelper.GetTempDirectory();

        WriteFile(root, "etc/modules-load.d/printer.conf", "# Parallel printers\nlp\n; also\nppdev\n");
        WriteFile(root, "usr/lib/modules-load.d/printer.conf", "hidden_by_etc\n");
        WriteFile(root, "usr/lib/modules-load.d/fwupd-i2c.conf", "i2c-dev\n");
        WriteFile(root, "usr/lib/modules-load.d/notes.txt", "not_a_conf_file\n");
        WriteFile(root, "etc/modules", "# /etc/modules\nloop max_loop=64\n");
        WriteFile(root, "etc/modprobe.d/blacklist.conf", "blacklist nouveau\ninstall usb-storage /bin/true\ninstall wl /sbin/modprobe --ignore-install wl\n");

        DriverLookup.StartRules rules = DriverLookup.ReadStartRules(root, "quiet module_blacklist=pcspkr,snd-pcsp modules-load=vfio splash");

        Assert.Equal(["i2c_dev", "loop", "lp", "ppdev", "vfio"], rules.LoadedAtBoot.Order(StringComparer.Ordinal));
        Assert.Equal(["nouveau", "pcspkr", "snd_pcsp", "usb_storage"], rules.Blocked.Order(StringComparer.Ordinal));
    }

    [Fact]
    public void StartTypeOf_Puts_Loading_At_Boot_Before_A_Blacklist()
    {
        DriverLookup.StartRules rules = new(new HashSet<string> { "lp", "both" }, new HashSet<string> { "nouveau", "both" });

        Assert.Equal(DriverStartType.SystemStart, DriverLookup.StartTypeOf("both", rules));
        Assert.Equal(DriverStartType.SystemStart, DriverLookup.StartTypeOf("lp", rules));
        Assert.Equal(DriverStartType.Disabled, DriverLookup.StartTypeOf("nouveau", rules));
        Assert.Equal(DriverStartType.OnDemand, DriverLookup.StartTypeOf("nvme", rules));
    }

    private static void WriteFile(string root, string path, string text)
    {
        string fullPath = Path.Combine(root, path);

        Directory.CreateDirectory(Path.GetDirectoryName(fullPath)!);
        File.WriteAllText(fullPath, text);
    }
}
#endif
