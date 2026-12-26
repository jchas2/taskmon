#if __LINUX__
using System.Diagnostics;
using Task.Monitor.System.Services.Thermal;
using Task.Monitor.System.Services.Thermal.Providers.Linux;
using Task.Monitor.Tests.Common;

namespace Task.Monitor.System.Services.Tests.Thermal;

public sealed class ThrottleMonitorTests
{
    private static string Counter(string root, int cpu, string kind) =>
        CpuFile(root, cpu, $"thermal_throttle/{kind}_throttle_total_time_ms");

    private static string CpuFile(string root, int cpu, string file) => Path.Combine(root, $"cpu{cpu}", file);

    [Fact]
    public void ListCounters_Takes_Every_Core_And_One_Counter_Per_Package()
    {
        using FileCleanupHelper cleanupHelper = new();
        string root = cleanupHelper.GetTempDirectory();

        WriteCpu(root, 0, package: 0);
        WriteCpu(root, 1, package: 0);
        WriteCpu(root, 10, package: 1);

        WriteFile(CpuFile(root, 2, "topology/physical_package_id"), "1");
        WriteFile(Path.Combine(root, "cpufreq/policy0/scaling_max_freq"), "3800000");

        Assert.Equal(
            [
                Counter(root, 0, "core"),
                Counter(root, 0, "package"),
                Counter(root, 1, "core"),
                Counter(root, 10, "core"),
                Counter(root, 10, "package")
            ],
            ThrottleMonitor.ListCounters(root));
    }

    [SkippableFact]
    public void Live_Throttle_Counters_Give_A_Pressure()
    {
        List<string> counters = ThrottleMonitor.ListCounters(ThrottleMonitor.SysCpu);

        Skip.If(counters.Count == 0, "no thermal_throttle counters: not an Intel CPU");

        ThrottleMonitor monitor = new();

        monitor.SetCounters(counters);

        long start = Stopwatch.GetTimestamp();

        Assert.Null(monitor.Read(start));
        Assert.NotNull(monitor.Read(start + Seconds(1.5)));
    }

    [Fact]
    public void Read_Is_Null_Until_Two_Reads_Apart()
    {
        using FileCleanupHelper cleanupHelper = new();
        string          root    = cleanupHelper.GetTempDirectory();
        ThrottleMonitor monitor = new();

        WriteCpu(root, 0, package: 0);
        monitor.SetCounters(ThrottleMonitor.ListCounters(root));

        Assert.Null(monitor.Read(Seconds(10)));
        Assert.Null(monitor.Read(Seconds(10)));
        Assert.Equal(ThermalPressure.Nominal, monitor.Read(Seconds(11.5)));

        monitor.SetCounters([]);
        Assert.Null(monitor.Read(Seconds(13)));
    }

    [Fact]
    public void Read_Leaves_Out_A_Counter_It_Cannot_Read()
    {
        using FileCleanupHelper cleanupHelper = new();
        string          root    = cleanupHelper.GetTempDirectory();
        ThrottleMonitor monitor = new();

        WriteCpu(root, 0, package: 0);
        WriteCpu(root, 1, package: 0);
        monitor.SetCounters(ThrottleMonitor.ListCounters(root));

        Assert.Null(monitor.Read(Seconds(0)));

        // CPU 1 goes offline, taking its counters with it.
        Directory.Delete(Path.Combine(root, "cpu1"), recursive: true);
        WriteFile(Counter(root, 0, "core"), "1300");

        Assert.Equal(ThermalPressure.Moderate, monitor.Read(Seconds(2)));

        Directory.Delete(Path.Combine(root, "cpu0"), recursive: true);
        Assert.Null(monitor.Read(Seconds(4)));
    }

    [Fact]
    public void Read_Takes_The_Most_Throttled_Counter_Over_The_Last_Five_Seconds()
    {
        using FileCleanupHelper cleanupHelper = new();
        string          root    = cleanupHelper.GetTempDirectory();
        ThrottleMonitor monitor = new();

        WriteCpu(root, 0, package: 0);
        WriteCpu(root, 1, package: 0);
        monitor.SetCounters(ThrottleMonitor.ListCounters(root));

        string core = Counter(root, 1, "core");

        Assert.Null(monitor.Read(Seconds(0)));
        Assert.Equal(ThermalPressure.Nominal, monitor.Read(Seconds(2)));

        // 400 ms throttled in the 4 s since the first read.
        WriteFile(core, "1400");
        Assert.Equal(ThermalPressure.Moderate, monitor.Read(Seconds(4)));

        // 3.4 s in 6 s.
        WriteFile(core, "4400");
        Assert.Equal(ThermalPressure.Heavy, monitor.Read(Seconds(6)));

        // The read at 2 s is the newest one 5 s old: still 3.4 s in 6 s.
        Assert.Equal(ThermalPressure.Heavy, monitor.Read(Seconds(8)));

        // Quiet since 8 s, which is now the newest read 5 s old.
        Assert.Equal(ThermalPressure.Nominal, monitor.Read(Seconds(14)));
    }

    private static long Seconds(double seconds) => (long)(seconds * Stopwatch.Frequency);

    [Theory]
    [InlineData(0.0,  ThermalPressure.Nominal)]
    [InlineData(0.01, ThermalPressure.Moderate)]
    [InlineData(0.49, ThermalPressure.Moderate)]
    [InlineData(0.5,  ThermalPressure.Heavy)]
    [InlineData(1.0,  ThermalPressure.Heavy)]
    public void ToPressure_Sets_The_Level_From_The_Share_Throttled(double share, ThermalPressure expected) =>
        Assert.Equal(expected, ThrottleMonitor.ToPressure(share));

    private static void WriteCpu(string root, int cpu, int package)
    {
        WriteFile(Counter(root, cpu, "core"), "1000");
        WriteFile(Counter(root, cpu, "package"), "5000");
        WriteFile(CpuFile(root, cpu, "topology/physical_package_id"), $"{package}");
    }

    private static void WriteFile(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, $"{text}\n");
    }
}
#endif
