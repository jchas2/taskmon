using Task.Monitor.System.Services.Process;

namespace Task.Monitor.System.Services.Tests.Process;

public sealed partial class ProcessServiceTests
{
    private const int MinimumDelay = 500;

    [SkippableFact]
    public void Should_Not_Grow_Its_Retained_State_Across_Cycles()
    {
        Skip.If(OperatingSystem.IsLinux(), "TODO: Linux - processes aren't enumerated yet (/proc/<pid>/stat, status, cmdline).");

        // The per pid state map is swept every cycle. If the sweep regressed, the map would keep a
        // state for every process that has ever been seen, and a recycled pid would inherit the
        // previous process's mean and max.
        ServiceController controller = new() { Delay = MinimumDelay };
        using SnapshotRecorder snapshots = new(controller);

        controller.AddService(new ProcessService() { Delay = MinimumDelay });
        controller.Start();

        // Six process cycles apart.
        int early = snapshots.WaitForUpdates(snapshot => snapshot.Processes, count: 2)?.Processes?.Metrics.ProcessCount ?? 0;
        int late  = snapshots.WaitForUpdates(snapshot => snapshot.Processes, count: 8)?.Processes?.Metrics.ProcessCount ?? 0;

        controller.Stop();

        Assert.True(early > 0);
        Assert.True(late > 0);

        // The published entry count tracks the live process list, so it must not drift upward with
        // the number of cycles run.
        Assert.True(Math.Abs(late - early) < early / 2);
    }

    [SkippableFact]
    public void Should_Publish_Process_Metrics_Through_The_Controller()
    {
        Skip.If(OperatingSystem.IsLinux(), "TODO: Linux - processes aren't enumerated yet (/proc/<pid>/stat, status, cmdline).");

        ServiceController controller = new() { Delay = MinimumDelay };
        using SnapshotRecorder snapshots = new(controller);

        controller.AddService(new ProcessService() { Delay = MinimumDelay });
        controller.Start();

        SystemSnapshot? latest = snapshots.WaitForUpdates(snapshot => snapshot.Processes, count: 3);
        controller.Stop();

        Assert.NotNull(latest);
        Assert.NotNull(latest!.Processes);

        ProcessMetrics metrics = latest.Processes!.Metrics;

        Assert.NotEmpty(metrics.Entries);
        Assert.Equal(metrics.Entries.Count, metrics.ProcessCount);

        Assert.True(metrics.ThreadCount >= metrics.ProcessCount);
        Assert.True(metrics.RunningCount <= metrics.ProcessCount);
    }

    [Fact]
    public void Should_Publish_Rates_That_Are_Finite_And_Non_Negative()
    {
        ServiceController controller = new() { Delay = MinimumDelay };
        using SnapshotRecorder snapshots = new(controller);

        controller.AddService(new ProcessService() { Delay = MinimumDelay });
        controller.Start();

        SystemSnapshot? latest = snapshots.WaitForUpdates(snapshot => snapshot.Processes, count: 3);
        controller.Stop();

        Assert.NotNull(latest?.Processes);

        foreach (ProcessEntry entry in latest!.Processes!.Metrics.Entries) {
            Assert.False(double.IsNaN(entry.CpuTimePercent));
            Assert.False(double.IsInfinity(entry.CpuTimePercent));
            Assert.False(double.IsNaN(entry.DiskBytesPerSecond));
            Assert.False(double.IsInfinity(entry.DiskBytesPerSecond));

            Assert.True(entry.CpuTimePercent >= 0.0);
            Assert.True(entry.DiskBytesPerSecond >= 0.0);
            Assert.True(entry.GpuTimePercent >= 0.0);

            Assert.True(entry.CpuTimePercentAvg <= entry.CpuTimePercentMax + double.Epsilon);
        }
    }

    [Fact]
    public void Should_Run_ProcessSystemService()
    {
        ProcessService service = new();
        service.Start();
        Thread.Sleep((int)(service.Delay * 1.5));
        service.Stop();
    }
}
