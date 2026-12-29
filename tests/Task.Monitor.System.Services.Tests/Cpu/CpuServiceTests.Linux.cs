#if __LINUX__
using Task.Monitor.System.Services.Cpu;
using Task.Monitor.Tests.Common;

namespace Task.Monitor.System.Services.Tests.Cpu;

public sealed partial class CpuServiceTests
{
    private const string Stat =
        "cpu  1000 50 300 8000 400 20 30 0 0 0\n" +
        "cpu0 500 25 150 4000 200 10 15 0 0 0\n" +
        "cpu1 500 25 150 4000 200 10 15 0 0 0\n" +
        "intr 123456 0 9 0\n" +
        "ctxt 987654\n" +
        "btime 1766200000\n";

    [Fact]
    public void FillCpuMetrics_Counts_IoWait_As_Idle_And_Interrupts_As_Kernel_And_Driver_Time()
    {
        CpuMetrics metrics = new();

        CpuService.FillCpuMetrics(metrics, new CpuService.CpuTimes(
            User: 200,
            Nice: 100,
            System: 100,
            Idle: 400,
            IoWait: 100,
            Irq: 50,
            SoftIrq: 50,
            Steal: 0));

        Assert.Equal(0.3, metrics.CpuPercentUserTime, 6);
        Assert.Equal(0.2, metrics.CpuPercentKernelTime, 6);
        Assert.Equal(0.5, metrics.CpuPercentIdleTime, 6);
        Assert.Equal(0.5, metrics.CpuTotalTime, 6);
        Assert.Equal(10.0, metrics.DriverTimePercent!.Value, 6);
    }

    [Fact]
    public void FillCpuMetrics_Counts_Steal_In_The_Total_Only()
    {
        CpuMetrics metrics = new();

        CpuService.FillCpuMetrics(metrics, new CpuService.CpuTimes(
            User: 500,
            Nice: 0,
            System: 0,
            Idle: 250,
            IoWait: 0,
            Irq: 0,
            SoftIrq: 0,
            Steal: 250));

        Assert.Equal(0.5, metrics.CpuTotalTime, 6);
        Assert.Equal(0.25, metrics.CpuPercentIdleTime, 6);
    }

    [Fact]
    public void FillCpuMetrics_Leaves_The_Metrics_Alone_When_No_Time_Passed()
    {
        CpuMetrics metrics = new();

        CpuService.FillCpuMetrics(metrics, default);

        Assert.Equal(0.0, metrics.CpuTotalTime);
        Assert.Null(metrics.DriverTimePercent);
    }

    [Theory]
    [InlineData("48K",   49152UL)]
    [InlineData("6144K", 6291456UL)]
    [InlineData("2M",    2097152UL)]
    [InlineData("512",   512UL)]
    [InlineData("big",   0UL)]
    public void ParseCacheSize_Reads_The_Suffix(string size, ulong expected) =>
        Assert.Equal(expected, CpuService.ParseCacheSize(size));

    [Theory]
    [InlineData("0-7",         8)]
    [InlineData("0,4",         2)]
    [InlineData("0-3,8,10-11", 7)]
    [InlineData("5",           1)]
    [InlineData("",            0)]
    public void ParseCpuList_Counts_Ranges_And_Single_Cpus(string list, int expected) =>
        Assert.Equal(expected, CpuService.ParseCpuList(list).Count);

    [Theory]
    [InlineData("Vendor ID:  ARM\n  BIOS Vendor ID:  QEMU\n  Model name:  Neoverse-N2\n    BIOS Model name:  virt\n    Model:  0\n", "ARM Neoverse-N2")]
    [InlineData("Vendor ID:  ARM\nModel name:  Cortex-A55\nModel:  0\nModel name:  Cortex-A76\nModel:  0\n", "ARM Cortex-A55 + Cortex-A76")]
    [InlineData("Vendor ID:  Apple\nModel name:  -\nModel:  0\nModel name:  -\n", "Apple")]
    [InlineData("", "")]
    public void ParseLscpuName_Joins_The_Vendor_And_Each_Kind_Of_Core(string output, string expected) =>
        Assert.Equal(expected, CpuService.ParseLscpuName(output));

    [Fact]
    public void ReadCpuName_Is_Empty_Without_A_Model_Name()
    {
        using FileCleanupHelper cleanupHelper = new();
        string path = cleanupHelper.GetTempFile(".txt");
        File.WriteAllText(path, "processor\t: 0\nBogoMIPS\t: 108.00\nCPU implementer\t: 0x41\n");

        Assert.Empty(CpuService.ReadCpuName(path));
    }

    [Fact]
    public void ReadCpuName_Reads_The_First_Model_Name()
    {
        using FileCleanupHelper cleanupHelper = new();
        string path = cleanupHelper.GetTempFile(".txt");
        File.WriteAllText(path, "processor\t: 0\nmodel\t\t: 126\nmodel name\t: Intel(R) Core(TM) i5-1038NG7 CPU @ 2.00GHz\n");

        Assert.Equal("Intel(R) Core(TM) i5-1038NG7 CPU @ 2.00GHz", CpuService.ReadCpuName(path));
    }

    [Fact]
    public void ReadSysfsSpecs_Counts_Each_Shared_Cache_Once()
    {
        using FileCleanupHelper cleanupHelper = new();
        string   root   = cleanupHelper.GetTempDirectory();
        CpuSpecs specs  = new();
        string   sysCpu = WriteSysCpu(root, withBaseFrequency: true);

        CpuService.ReadSysfsSpecs(ref specs, sysCpu, root);

        Assert.Equal(2UL * (48 + 32) * 1024, specs.CpuL1CacheBytes);
        Assert.Equal(2UL * 512 * 1024, specs.CpuL2CacheBytes);
        Assert.Equal(6144UL * 1024, specs.CpuL3CacheBytes);
        Assert.Equal(1u, specs.CpuSockets);
    }

    [Fact]
    public void ReadSysfsSpecs_Leaves_The_Defaults_Without_Sysfs()
    {
        using FileCleanupHelper cleanupHelper = new();
        string   root  = cleanupHelper.GetTempDirectory();
        CpuSpecs specs = new() { CpuSockets = 1 };

        CpuService.ReadSysfsSpecs(ref specs, Path.Combine(root, "missing"), root);

        Assert.Equal(1u, specs.CpuSockets);
        Assert.Equal(0.0, specs.CpuFrequency);
        Assert.Equal(0UL, specs.CpuL3CacheBytes);
        Assert.Equal(0UL, specs.CpuPerformanceCores);
    }

    [Fact]
    public void ReadSysfsSpecs_Reads_Hybrid_Core_Counts_And_Frequencies()
    {
        using FileCleanupHelper cleanupHelper = new();
        string   root   = cleanupHelper.GetTempDirectory();
        CpuSpecs specs  = new();
        string   sysCpu = WriteSysCpu(root, withBaseFrequency: true);

        WriteFile(Path.Combine(root, "cpu_core", "cpus"), "0-1");
        WriteFile(Path.Combine(root, "cpu_atom", "cpus"), "2-3");

        CpuService.ReadSysfsSpecs(ref specs, sysCpu, root);

        Assert.Equal(2UL, specs.CpuPerformanceCores);
        Assert.Equal(2UL, specs.CpuEfficiencyCores);
        Assert.Equal(3800.0, specs.CpuPerformanceFrequency);
        Assert.Equal(2400.0, specs.CpuEfficiencyFrequency);
    }

    [Fact]
    public void ReadSysfsSpecs_Reads_This_Machine()
    {
        CpuSpecs specs = new();

        CpuService.ReadSysfsSpecs(ref specs, "/sys/devices/system/cpu", "/sys/devices");

        Assert.True(specs.CpuSockets >= 1);
    }

    [Fact]
    public void ReadSysfsSpecs_Takes_The_Base_Frequency_Before_The_Maximum()
    {
        using FileCleanupHelper cleanupHelper = new();
        string   root     = cleanupHelper.GetTempDirectory();
        CpuSpecs withBase = new();
        CpuSpecs maxOnly  = new();

        CpuService.ReadSysfsSpecs(ref withBase, WriteSysCpu(Path.Combine(root, "a"), withBaseFrequency: true), root);
        CpuService.ReadSysfsSpecs(ref maxOnly, WriteSysCpu(Path.Combine(root, "b"), withBaseFrequency: false), root);

        Assert.Equal(2000.0, withBase.CpuFrequency);
        Assert.Equal(3800.0, maxOnly.CpuFrequency);
    }

    [Theory]
    [InlineData("flags\t\t: fpu vme de pse msr vmx smx est", true)]
    [InlineData("flags\t\t: fpu vme de pse msr svm lm", true)]
    [InlineData("flags\t\t: fpu vme de pse msr smx est", false)]
    [InlineData("flags\t\t: fpu vmx_extra", false)]
    public void ReadVirtualizationEnabled_Looks_For_The_Vmx_Or_Svm_Flag(string flagsLine, bool expected)
    {
        using FileCleanupHelper cleanupHelper = new();
        string cpuInfo = cleanupHelper.GetTempFile(".txt");
        File.WriteAllText(cpuInfo, $"processor\t: 0\nmodel name\t: Test CPU\n{flagsLine}\n");

        Assert.Equal(expected, CpuService.ReadVirtualizationEnabled(cpuInfo, Path.Combine(Path.GetTempPath(), "no-kvm-here")));
    }

    [Fact]
    public void ReadVirtualizationEnabled_Takes_Kvm_Without_A_Flag()
    {
        using FileCleanupHelper cleanupHelper = new();
        string cpuInfo = cleanupHelper.GetTempFile(".txt");
        string kvm     = cleanupHelper.GetTempFile(".kvm");
        File.WriteAllText(cpuInfo, "processor\t: 0\nFeatures\t: fp asimd evtstrm\n");
        File.WriteAllText(kvm, string.Empty);

        Assert.True(CpuService.ReadVirtualizationEnabled(cpuInfo, kvm));
    }

    [Fact]
    public void Since_Never_Goes_Below_Zero()
    {
        CpuService.CpuTimes earlier = new(
            10,
            0,
            10,
            100,
            50,
            0,
            0,
            0);

        CpuService.CpuTimes later   = new(
            20,
            0,
            15,
            150,
            40,
            0,
            0,
            0);

        CpuService.CpuTimes delta = later.Since(earlier);

        Assert.Equal(0UL, delta.IoWait);
        Assert.Equal(10UL, delta.User);
        Assert.Equal(65UL, delta.Total);
    }

    [Fact]
    public void TryParseCpuTimes_Reads_The_Fields_An_Old_Kernel_Has()
    {
        Assert.True(CpuService.TryParseCpuTimes(" 1 2 3 4"u8, out CpuService.CpuTimes times));

        Assert.Equal(new CpuService.CpuTimes(
            1,
            2,
            3,
            4,
            0,
            0,
            0,
            0), times);
    }

    [Fact]
    public void TryParseCpuTimes_Rejects_A_Field_That_Is_Not_A_Number() =>
        Assert.False(CpuService.TryParseCpuTimes(" 1 2 x 4"u8, out _));

    [Fact]
    public void TryParseStat_Is_False_Without_A_Total_Line()
    {
        List<CpuService.CoreTimes> cores = [];

        Assert.False(CpuService.TryParseStat("cpu0 1 2 3 4\nctxt 5\n"u8, out _, cores));
    }

    [Fact]
    public void TryParseStat_Reads_The_Total_And_Each_Processor()
    {
        List<CpuService.CoreTimes> cores = [];

        Assert.True(CpuService.TryParseStat(global::System.Text.Encoding.ASCII.GetBytes(Stat), out CpuService.CpuTimes total, cores));

        Assert.Equal(new CpuService.CpuTimes(
            1000,
            50,
            300,
            8000,
            400,
            20,
            30,
            0), total);

        Assert.Equal([0, 1], cores.Select(core => core.Cpu));
        Assert.Equal(500UL, cores[1].Times.User);
    }

    [Fact]
    public void TryParseStat_Reads_This_Machine()
    {
        List<CpuService.CoreTimes> cores = [];

        Assert.True(CpuService.TryParseStat(File.ReadAllBytes("/proc/stat"), out CpuService.CpuTimes total, cores));

        Assert.True(total.Total > 0);
        Assert.NotEmpty(cores);
    }

    private static void WriteCache(
        string processor,
        int    index,
        string level,
        string type,
        string size,
        string shared)
    {
        string cache = Path.Combine(processor, "cache", $"index{index}");

        WriteFile(Path.Combine(cache, "level"), level);
        WriteFile(Path.Combine(cache, "type"), type);
        WriteFile(Path.Combine(cache, "size"), size);
        WriteFile(Path.Combine(cache, "shared_cpu_list"), shared);
    }

    private static void WriteFile(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text + "\n");
    }

    // A fake /sys/devices/system/cpu with two cores of two threads each: their own L1 and L2, and
    // one L3 they share.
    private static string WriteSysCpu(string root, bool withBaseFrequency)
    {
        string sysCpu = Path.Combine(root, "system", "cpu");

        for (int cpu = 0; cpu < 4; cpu++) {
            string processor = Path.Combine(sysCpu, $"cpu{cpu}");
            string siblings  = cpu % 2 == 0 ? $"{cpu},{cpu + 1}" : $"{cpu - 1},{cpu}";

            WriteFile(Path.Combine(processor, "topology", "physical_package_id"), "0");
            WriteFile(Path.Combine(processor, "cpufreq", "cpuinfo_max_freq"), cpu < 2 ? "3800000" : "2400000");

            if (withBaseFrequency) {
                WriteFile(Path.Combine(processor, "cpufreq", "base_frequency"), "2000000");
            }

            WriteCache(
                processor,
                0,
                "1",
                "Data",
                "48K",
                siblings);

            WriteCache(
                processor,
                1,
                "1",
                "Instruction",
                "32K",
                siblings);

            WriteCache(
                processor,
                2,
                "2",
                "Unified",
                "512K",
                siblings);

            WriteCache(
                processor,
                3,
                "3",
                "Unified",
                "6144K",
                "0-3");
        }

        // Not processors, and not to be counted as one.
        Directory.CreateDirectory(Path.Combine(sysCpu, "cpufreq"));
        Directory.CreateDirectory(Path.Combine(sysCpu, "cpuidle"));

        return sysCpu;
    }
}
#endif
