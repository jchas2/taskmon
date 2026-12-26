#if __LINUX__
using Task.Monitor.System.Services.Cpu;
using Task.Monitor.Tests.Common;

namespace Task.Monitor.System.Services.Tests.Cpu;

public sealed class CpuSpeedCapsTests
{
    [Fact]
    public void Read_Averages_The_Caps_Over_The_Cpus()
    {
        using FileCleanupHelper cleanupHelper = new();
        string       root = cleanupHelper.GetTempDirectory();
        CpuSpeedCaps caps = new();

        // Two efficiency cores capped at half speed beside two performance cores.
        WritePolicy(
            root,
            0,
            "0 1",
            maxKhz: 1_200_000,
            hardwareMaxKhz: 2_400_000);

        WritePolicy(
            root,
            2,
            "2 3",
            maxKhz: 3_800_000,
            hardwareMaxKhz: 3_800_000);

        caps.List(root);

        Assert.Equal(2, caps.Count);
        Assert.Equal(75.0, caps.Read()!.Value, 6);
    }

    [Fact]
    public void Read_Gives_Full_Speed_Without_A_Cap()
    {
        using FileCleanupHelper cleanupHelper = new();
        string       root = cleanupHelper.GetTempDirectory();
        CpuSpeedCaps caps = new();

        WritePolicy(
            root,
            0,
            "0",
            maxKhz: 3_800_000,
            hardwareMaxKhz: 3_800_000);

        caps.List(root);

        Assert.Equal(100.0, caps.Read());
    }

    [Fact]
    public void Read_Is_Null_Without_Cpufreq()
    {
        using FileCleanupHelper cleanupHelper = new();
        CpuSpeedCaps caps = new();

        caps.List(cleanupHelper.GetTempDirectory());

        Assert.Equal(0, caps.Count);
        Assert.Null(caps.Read());
    }

    [SkippableFact]
    public void Read_Reads_This_Machine()
    {
        CpuSpeedCaps caps = new();

        caps.List();

        Skip.If(caps.Count == 0, "no cpufreq policies");
        Assert.InRange(caps.Read()!.Value, 0.0, 100.0);
    }

    [Fact]
    public void Read_Skips_A_Policy_With_No_Cpu_Online()
    {
        using FileCleanupHelper cleanupHelper = new();
        string       root = cleanupHelper.GetTempDirectory();
        CpuSpeedCaps caps = new();

        WritePolicy(
            root,
            0,
            "0",
            maxKhz: 3_800_000,
            hardwareMaxKhz: 3_800_000);

        WritePolicy(
            root,
            1,
            "",
            maxKhz: 400_000,
            hardwareMaxKhz: 3_800_000);

        caps.List(root);

        Assert.Equal(1, caps.Count);
        Assert.Equal(100.0, caps.Read());
    }

    [Fact]
    public void Read_Takes_Intel_Pstates_Cap_On_Every_Policy()
    {
        using FileCleanupHelper cleanupHelper = new();
        string       root = cleanupHelper.GetTempDirectory();
        CpuSpeedCaps caps = new();

        // intel_pstate keeps its own cap out of scaling_max_freq.
        WritePolicy(
            root,
            0,
            "0",
            maxKhz: 3_800_000,
            hardwareMaxKhz: 3_800_000);

        WritePolicy(
            root,
            1,
            "1",
            maxKhz: 1_900_000,
            hardwareMaxKhz: 3_800_000);

        WriteFile(Path.Combine(root, "intel_pstate", "max_perf_pct"), "60");
        caps.List(root);

        Assert.Equal(55.0, caps.Read()!.Value, 6);
    }

    private static void WriteFile(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, $"{text}\n");
    }

    private static void WritePolicy(
        string root,
        int    number,
        string cpus,
        long   maxKhz,
        long   hardwareMaxKhz)
    {
        string policy = Path.Combine(root, "cpufreq", $"policy{number}");

        WriteFile(Path.Combine(policy, "affected_cpus"), cpus);
        WriteFile(Path.Combine(policy, "scaling_max_freq"), $"{maxKhz}");
        WriteFile(Path.Combine(policy, "cpuinfo_max_freq"), $"{hardwareMaxKhz}");
    }
}
#endif
