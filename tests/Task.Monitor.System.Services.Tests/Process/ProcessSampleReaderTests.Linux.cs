#if __LINUX__
using Task.Monitor.System.Services.Process;
using SysDiag = System.Diagnostics;

namespace Task.Monitor.System.Services.Tests.Process;

public sealed class ProcessSampleReaderTests
{
    private const int ENOENT      = 2;
    private const int KthreaddPid = 2;

    [Fact]
    public void ListPids_Includes_Init_And_This_Process()
    {
        List<int> pids = ProcessSampleReader.ListPids();

        Assert.Contains(1, pids);
        Assert.Contains(Environment.ProcessId, pids);
    }

    [Fact]
    public void ReadAll_Forgets_A_Process_That_Exited()
    {
        ProcessSampleReader reader = new();

        using SysDiag::Process sleeper = SysDiag::Process.Start("/bin/sleep", "30");

        try {
            Assert.Contains(reader.ReadAll(null), sample => sample.Pid == sleeper.Id);
            Assert.True(reader.Knows(sleeper.Id));
        }
        finally {
            sleeper.Kill();
            sleeper.WaitForExit();
        }

        Assert.DoesNotContain(reader.ReadAll(null), sample => sample.Pid == sleeper.Id);
        Assert.False(reader.Knows(sleeper.Id));
    }

    [SkippableFact]
    public void Read_Describes_A_Kernel_Thread()
    {
        Skip.IfNot(
            File.Exists($"/proc/{KthreaddPid}/stat") && File.ReadAllText($"/proc/{KthreaddPid}/stat").Contains("(kthreadd)"),
            "pid 2 isn't kthreadd here, as in a container");

        ProcessSample? sample = new ProcessSampleReader().Read(KthreaddPid, out _);

        Assert.NotNull(sample);
        Assert.Equal("kthreadd", sample.ProcessName);
        Assert.Equal(ProcessAccount.Root, sample.Account);
        Assert.True(sample.IsDaemon);
        Assert.Empty(sample.CmdLine);
        Assert.Empty(sample.FileName);
    }

    [Fact]
    public void Read_Describes_This_Process()
    {
        using SysDiag::Process current = SysDiag::Process.GetCurrentProcess();

        ProcessSample? sample = new ProcessSampleReader().Read(Environment.ProcessId, out int error);

        Assert.NotNull(sample);
        Assert.Equal(0, error);
        Assert.Equal(Environment.ProcessId, sample.Pid);
        Assert.False(string.IsNullOrWhiteSpace(sample.ProcessName));
        Assert.Equal(Environment.UserName, sample.UserName);
        Assert.True(File.Exists(sample.FileName));
        Assert.NotEmpty(sample.CmdLine);
        Assert.True(sample.ThreadCount > 1);
        Assert.True(sample.UsedMemory > 0);
        Assert.True(sample.CommittedMemory > 0);
        Assert.True(sample.UserTime + sample.KernelTime > 0);
        Assert.False(sample.IsDaemon);

        // /proc/stat keeps the boot time to the second.
        Assert.InRange(
            sample.StartTimeUtc,
            current.StartTime.ToUniversalTime().AddSeconds(-2),
            current.StartTime.ToUniversalTime().AddSeconds(2));
    }

    [Fact]
    public void Read_Returns_Null_And_The_Errno_For_A_Missing_Process()
    {
        Assert.Null(new ProcessSampleReader().Read(int.MaxValue, out int error));
        Assert.Equal(ENOENT, error);
    }

    [Theory]
    [InlineData("bash",            "/usr/bin/bash",                            "bash")]
    [InlineData("gnome-shell-cal", "/usr/libexec/gnome-shell-calendar-server", "gnome-shell-calendar-server")]
    [InlineData("gnome-shell-cal", "",                                         "gnome-shell-cal")]
    [InlineData("systemd-journal", "/usr/lib/systemd/systemd-journald",        "systemd-journald")]
    [InlineData("python3.12-long", "/usr/bin/python3",                         "python3.12-long")]
    public void ResolveName_Takes_The_Full_Name_When_The_Kernel_Cut_It_Short(string kernelName, string argv0, string expected) =>
        Assert.Equal(expected, ProcessSampleReader.ResolveName(kernelName, argv0));
}
#endif
