#if __APPLE__
using Task.Monitor.System.Services;
using Task.Monitor.Tests.Common;
using SysDiag = System.Diagnostics;

namespace Task.Monitor.System.Services.Tests;

public sealed class DeviceChangeNotifierTests
{
    private const string HdiUtil = "/usr/bin/hdiutil";

    private static readonly TimeSpan notificationTimeout = TimeSpan.FromSeconds(10);
    private static readonly char[]   outputSeparators    = ['\n', '\t', ' '];

    [SkippableFact]
    public void DeviceChanged_Raises_Storage_When_A_Disk_Image_Attaches_And_Detaches()
    {
        Skip.IfNot(File.Exists(HdiUtil), $"{HdiUtil} is not available");

        string folder = Path.Combine(Path.GetTempPath(), $"taskmon-{Guid.NewGuid():N}");
        string image  = Path.Combine(folder, "device-change.dmg");

        Directory.CreateDirectory(folder);

        using ManualResetEventSlim storageChanged = new(initialState: false);
        DeviceChangeNotifier       notifier       = new();

        notifier.DeviceChanged += category => {
            if (category == DeviceCategory.Storage) {
                storageChanged.Set();
            }
        };

        string? device = null;

        try {
            (int created, _) = RunHdiUtil(
                "create",
                "-size",
                "4m",
                "-fs",
                "HFS+",
                "-volname",
                "taskmon-test",
                image);

            Skip.If(created != 0, "hdiutil could not create a disk image here");

            notifier.Start();

            (int attached, string output) = RunHdiUtil("attach", "-nomount", image);
            Skip.If(attached != 0, "hdiutil could not attach a disk image here");

            device = output.Split(outputSeparators, StringSplitOptions.RemoveEmptyEntries)
                .FirstOrDefault(word => word.StartsWith("/dev/disk", StringComparison.Ordinal));

            Assert.NotNull(device);
            Assert.True(storageChanged.Wait(notificationTimeout), "attaching should raise Storage");

            storageChanged.Reset();
            RunHdiUtil("detach", device);
            device = null;

            Assert.True(storageChanged.Wait(notificationTimeout), "detaching should raise Storage");
        }
        finally {
            if (device != null) {
                RunHdiUtil("detach", "-force", device);
            }

            notifier.Dispose();
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void Dispose_Without_Start_Is_Safe()
    {
        DeviceChangeNotifier notifier = new();

        notifier.Dispose();
    }

    private static (int ExitCode, string Output) RunHdiUtil(params string[] arguments)
    {
        SysDiag::ProcessStartInfo startInfo = new(HdiUtil) {
            RedirectStandardOutput = true,
            RedirectStandardError  = true
        };

        foreach (string argument in arguments) {
            startInfo.ArgumentList.Add(argument);
        }

        using SysDiag::Process process = SysDiag::Process.Start(startInfo)!;

        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();

        return (process.ExitCode, output);
    }

    [Fact]
    public void Start_And_Dispose_Are_Idempotent()
    {
        DeviceChangeNotifier notifier = new();

        notifier.Start();
        notifier.Start();
        notifier.Dispose();
        notifier.Dispose();
    }

    [Fact]
    public void Start_Logs_The_Registrations()
    {
        using TraceCapture capture = new();

        DeviceChangeNotifier notifier = new();

        try {
            notifier.Start();
        }
        finally {
            notifier.Dispose();
        }

        IReadOnlyList<string> lines = capture.LinesContaining($"{nameof(DeviceChangeNotifier)}: ");

        Assert.Contains(lines, line => line.Contains(" OK for ", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, line => line.Contains("FAILED", StringComparison.Ordinal));
    }

    [Fact]
    public void Start_Then_Dispose_Is_Safe()
    {
        DeviceChangeNotifier notifier = new();

        notifier.Start();
        notifier.Dispose();
    }
}
#endif
