#if __LINUX__
namespace Task.Monitor.System.Tests;

public sealed partial class SystemInfoTests
{
    private const string OsReleasePath = "/etc/os-release";
    private const string PrettyNameKey = "PRETTY_NAME=";

    [Fact]
    public void GetKernelRelease_Keeps_The_Whole_Version()
    {
        string? release = SystemInfo.GetKernelRelease();

        testOutputHelper.WriteLine($"Kernel: {release}");
        Assert.Equal(File.ReadAllText("/proc/sys/kernel/osrelease").TrimEnd('\n'), release);
        Assert.StartsWith(Environment.OSVersion.Version.ToString(2), release);
    }

    [SkippableFact]
    public void GetOsVersion_Is_The_Distributions_Own_Name()
    {
        string? line = File.Exists(OsReleasePath)
            ? File.ReadLines(OsReleasePath).FirstOrDefault(text => text.StartsWith(PrettyNameKey, StringComparison.Ordinal))
            : null;

        Skip.If(line is null, $"{OsReleasePath} has no {PrettyNameKey} here");

        Assert.Equal(line[PrettyNameKey.Length..].Trim('"', '\''), SystemInfo.GetOsVersion());
    }
}
#endif
