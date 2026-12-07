using System.Reflection;
using Task.Monitor.Configuration;
using Task.Monitor.Gui.Controls.Processes;
using Task.Monitor.System.Services;
using Task.Monitor.System.Services.Process;
using Task.Monitor.System.Tests.Controls;
using Task.Monitor.Tests.Common;

namespace Task.Monitor.Tests.Gui.Controls.Processes;

public sealed class ProcessControlFollowTests
{
    private readonly RunContextHelper runContextHelper;
    private readonly RunContext       runContext;

    public ProcessControlFollowTests()
    {
        runContextHelper = new RunContextHelper();
        runContext       = runContextHelper.GetRunContext();
    }

    [Fact]
    public void A_Followed_Process_Keeps_Its_Selection_When_The_List_Re_Sorts()
    {
        ProcessControl ctrl = CreateControl(followSelectedItem: true);
        RaiseSnapshotUpdated(runContext.ServiceController, BuildSnapshot((1111, 0.9), (2222, 0.5), (3333, 0.1)));

        RaiseSnapshotUpdated(runContext.ServiceController, BuildSnapshot((3333, 0.9), (2222, 0.5), (1111, 0.1)));

        Assert.Equal(1111, ctrl.SelectedProcessId);

        ctrl.Unload();
    }

    [Fact]
    public void A_Followed_Process_Keeps_Its_Selection_When_The_Sort_Changes()
    {
        ProcessControl ctrl = CreateControl(followSelectedItem: true);
        RaiseSnapshotUpdated(runContext.ServiceController, FourProcesses());
        Press(ctrl, ConsoleKey.DownArrow);

        // Ascending puts 2222 on the third row, and the selection goes with it.
        Press(ctrl, ConsoleKey.A);

        Assert.Equal(2222, ctrl.SelectedProcessId);

        ctrl.Unload();
    }

    [Fact]
    public void A_Sort_Change_Selects_The_Top_Row_When_Not_Following()
    {
        ProcessControl ctrl = CreateControl(followSelectedItem: false);
        RaiseSnapshotUpdated(runContext.ServiceController, FourProcesses());
        Press(ctrl, ConsoleKey.DownArrow);

        Press(ctrl, ConsoleKey.A);

        Assert.Equal(4444, ctrl.SelectedProcessId);

        ctrl.Unload();
    }

    private static SystemSnapshot BuildSnapshot(params (int pid, double cpu)[] entries) =>
        new() {
            Processes = new ProcessInfo {
                Metrics = new ProcessMetrics {
                    Entries = entries.Select(e => new ProcessEntry {
                        Pid             = e.pid,
                        ProcessName     = $"proc{e.pid}",
                        FileDescription = $"Process {e.pid}",
                        CpuTimePercent  = e.cpu,
                    }).ToList(),
                },
            },
        };

    private ProcessControl CreateControl(bool followSelectedItem)
    {
        ProcessControl ctrl = new(
            runContext.ServiceController,
            runContext.Terminal,
            runContext.AppConfig) {
            FollowSelectedItem = followSelectedItem,
            Width              = 120,
            Height             = 20
        };

        ctrl.Load();
        ctrl.Resize();

        return ctrl;
    }

    private static SystemSnapshot FourProcesses() =>
        BuildSnapshot(
            (1111, 0.9),
            (2222, 0.5),
            (3333, 0.3),
            (4444, 0.1));

    private static void Press(ProcessControl ctrl, ConsoleKey key)
    {
        bool handled = false;
        ctrl.KeyPressed(ControlHelper.GetConsoleKeyInfo(key), ref handled);
    }

    private static void RaiseSnapshotUpdated(ServiceController serviceController, SystemSnapshot snapshot)
    {
        FieldInfo? field = typeof(ServiceController).GetField(
            "SystemSnapshotUpdated", BindingFlags.NonPublic | BindingFlags.Instance);

        MulticastDelegate? handler = (MulticastDelegate?)field!.GetValue(serviceController);
        handler?.DynamicInvoke(serviceController, new SystemSnapshotEventArgs(snapshot));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SelectProcess_Selects_The_Process_Whether_Or_Not_Following(bool followSelectedItem)
    {
        ProcessControl ctrl = CreateControl(followSelectedItem);
        RaiseSnapshotUpdated(runContext.ServiceController, BuildSnapshot((1111, 0.9), (2222, 0.5), (3333, 0.1)));

        ctrl.SelectProcess(3333);

        Assert.Equal(3333, ctrl.SelectedProcessId);

        ctrl.Unload();
    }

    [Fact]
    public void The_Selected_Row_Stays_Put_When_The_List_Re_Sorts_And_Not_Following()
    {
        ProcessControl ctrl = CreateControl(followSelectedItem: false);
        RaiseSnapshotUpdated(runContext.ServiceController, BuildSnapshot((1111, 0.9), (2222, 0.5), (3333, 0.1)));
        Press(ctrl, ConsoleKey.DownArrow);

        RaiseSnapshotUpdated(runContext.ServiceController, BuildSnapshot((3333, 0.9), (1111, 0.5), (2222, 0.1)));

        Assert.Equal(1111, ctrl.SelectedProcessId);

        ctrl.Unload();
    }

    [Fact]
    public void The_Top_Row_Stays_Selected_When_The_List_Re_Sorts_And_Not_Following()
    {
        ProcessControl ctrl = CreateControl(followSelectedItem: false);
        RaiseSnapshotUpdated(runContext.ServiceController, BuildSnapshot((1111, 0.9), (2222, 0.5), (3333, 0.1)));

        RaiseSnapshotUpdated(runContext.ServiceController, BuildSnapshot((3333, 0.9), (2222, 0.5), (1111, 0.1)));

        // The highest CPU user is always the one selected.
        Assert.Equal(3333, ctrl.SelectedProcessId);

        ctrl.Unload();
    }
}
