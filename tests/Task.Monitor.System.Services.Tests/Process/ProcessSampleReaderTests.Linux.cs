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
    public void Read_Names_A_Process_Started_From_A_Versions_Folder()
    {
        string root    = Directory.CreateTempSubdirectory("taskmon-names-").FullName;

        string program = Path.Combine(
            root,
            "launch-name",
            "versions",
            "2.1.358");

        Directory.CreateDirectory(Path.GetDirectoryName(program)!);
        File.Copy("/bin/bash", program);

        try {
            // Waits on its input until it is killed.
            using SysDiag::Process child = SysDiag::Process.Start(
                new SysDiag::ProcessStartInfo(program, ["-c", "read"]) { RedirectStandardInput = true })!;

            try {
                Assert.Equal("launch-name", new ProcessSampleReader().Read(child.Id, out _)?.ProcessName);
            }
            finally {
                child.Kill();
                child.WaitForExit();
            }
        }
        finally {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void Read_Returns_Null_And_The_Errno_For_A_Missing_Process()
    {
        Assert.Null(new ProcessSampleReader().Read(int.MaxValue, out int error));
        Assert.Equal(ENOENT, error);
    }

    [Theory]
    [InlineData("2.1.358",     "/opt/2.1.358",     "/opt/2.1.358")]
    [InlineData("2.1.358",     "",                 "")]
    [InlineData("bash",        "-bash",            "/usr/bin/bash")]
    [InlineData("dbus-daemon", "@dbus-daemon",     "/usr/bin/dbus-daemon")]
    [InlineData("python3.14",  "python3",          "/usr/bin/python3.14")]
    [InlineData("my-script",   "/usr/bin/python3", "/usr/bin/python3.14")]
    public void ResolveName_Keeps_The_Kernel_Name_Otherwise(string kernelName, string argv0, string executablePath) =>
        Assert.Equal(kernelName, ProcessSampleReader.ResolveName(kernelName, argv0, executablePath));

    [Theory]
    [InlineData("2.1.358",         "rider",                                  "/opt/rider/versions/2.1.358",           "rider")]
    [InlineData("2.1.358",         "ugrep",                                  "/opt/rider/versions/2.1.358",           "ugrep")]
    [InlineData("2.1.358",         "/opt/rider/versions/2.1.358",            "/opt/rider/versions/2.1.358",           "rider")]
    [InlineData("2.1.358",         "/opt/rider/versions/2.1.358",            "/opt/rider/versions/2.1.358 (deleted)", "rider")]
    [InlineData("v20.1.0",         "/opt/tool/versions/v20.1.0",             "/opt/tool/versions/v20.1.0",             "tool")]
    [InlineData("1.2.3-beta.2026", "/opt/tool/versions/1.2.3-beta.20261229", "/opt/tool/versions/1.2.3-beta.20261229", "tool")]
    public void ResolveName_Replaces_A_Version(
        string kernelName,
        string argv0,
        string executablePath,
        string expected) =>
        Assert.Equal(expected, ProcessSampleReader.ResolveName(kernelName, argv0, executablePath));

    [Theory]
    [InlineData("bash",            "/usr/bin/bash",                            "bash")]
    [InlineData("gnome-shell-cal", "/usr/libexec/gnome-shell-calendar-server", "gnome-shell-calendar-server")]
    [InlineData("gnome-shell-cal", "",                                         "gnome-shell-cal")]
    [InlineData("systemd-journal", "/usr/lib/systemd/systemd-journald",        "systemd-journald")]
    [InlineData("python3.12-long", "/usr/bin/python3",                         "python3.12-long")]
    public void ResolveName_Takes_The_Full_Name_When_The_Kernel_Cut_It_Short(string kernelName, string argv0, string expected) =>
        Assert.Equal(expected, ProcessSampleReader.ResolveName(kernelName, argv0, argv0));
}
#endif
