using System.Reflection;
using Moq;
using Task.Monitor.Configuration;
using Task.Monitor.Gui.Controls.Processes;
using Task.Monitor.System.Controls;
using Task.Monitor.System.Screens;
using Task.Monitor.System.Services;
using Task.Monitor.System.Services.Process;
using Task.Monitor.System.Tests.Controls;
using Task.Monitor.Tests.Common;
using Task.Monitor.Tests.Process;
using Xunit.Abstractions;

namespace Task.Monitor.Tests.Gui.Controls.Processes;

public sealed class ProcessesControlTests : IDisposable
{
    private const string DefaultFooterText  = "s Sort   k End Task   f Filter   ↑ ↓ pgup pgdn Scroll";
    private const string FilteredFooterText = "s Sort   k End Task   f Filter   esc Clear Filter   ↑ ↓ pgup pgdn Scroll";

    private readonly ITestOutputHelper outputHelper;
    private readonly RunContextHelper  runContextHelper;
    private readonly RunContext        runContext;

    public ProcessesControlTests(ITestOutputHelper outputHelper)
    {
        this.outputHelper = outputHelper;
        runContextHelper  = new RunContextHelper();
        runContext        = runContextHelper.GetRunContext();
    }

    [Fact]
    public void Arrow_Down_Syncs_To_ProcessInfoControl()
    {
        ProcessesControl ctrl = new(
            runContext.ServiceController,
            runContext.Terminal,
            runContext.AppConfig) {
            Width  = 160,
            Height = 40
        };

        ctrl.Load();
        ctrl.Resize();

        RaiseSnapshotUpdated(runContext.ServiceController, BuildSnapshot(1111, 2222));

        bool handled = false;
        ctrl.KeyPressed(ControlHelper.GetConsoleKeyInfo(ConsoleKey.DownArrow), ref handled);

        Assert.Equal(2222, ctrl.ProcessControl.SelectedProcessId);
        Assert.Equal(2222, ctrl.ProcessInfoControl.SelectedProcessId);

        ctrl.Unload();
    }

    [Fact]
    public void A_And_D_Save_The_Sort_Direction_To_The_Settings()
    {
        ProcessesControl ctrl = CreateFocusableControl();

        Press(ctrl, new ConsoleKeyInfo(
            'a',
            ConsoleKey.A,
            false,
            false,
            false));

        Assert.True(runContext.AppConfig.SortAscending);

        Press(ctrl, new ConsoleKeyInfo(
            'd',
            ConsoleKey.D,
            false,
            false,
            false));
        
        Assert.False(runContext.AppConfig.SortAscending);

        ctrl.Unload();
    }

    [Fact]
    public void A_Process_Requested_From_Health_Stays_Selected_After_A_Re_Sort()
    {
        ProcessesControl ctrl = CreateFocusableControl();

        RaiseSnapshotUpdated(runContext.ServiceController, BuildSnapshot((1111, 0.9), (2222, 0.5), (3333, 0.1)));
        ctrl.ProcessControl.SelectProcess(3333);
        Assert.Equal(3333, ctrl.ProcessControl.SelectedProcessId);

        RaiseSnapshotUpdated(runContext.ServiceController, BuildSnapshot((3333, 0.9), (1111, 0.5), (2222, 0.1)));

        Assert.Equal(3333, ctrl.ProcessControl.SelectedProcessId);

        ctrl.Unload();
    }

    private static SystemSnapshot BuildSnapshot(params int[] pids) =>
        BuildSnapshot(pids.Select((pid, i) => (pid, cpu: 1.0 - i * 0.1)).ToArray());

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

    private string CapturedOutput() =>
        string.Concat(runContextHelper.terminal.Invocations
            .Where(invocation => invocation.Method.Name == "Write"
                && invocation.Arguments.Count == 1
                && invocation.Arguments[0] is string)
            .Select(invocation => (string)invocation.Arguments[0]!));

    [Fact]
    public void Constructor_With_Null_Terminal_Throws_ArgumentNullException() =>
        Assert.Throws<ArgumentNullException>(() =>
            new ProcessesControl(
                runContext.ServiceController,
                null!,
                runContext.AppConfig));

    [Fact]
    public void Constructor_With_Valid_Args_Initialises_Successfully()
    {
        ProcessesControl ctrl = new(
            runContext.ServiceController,
            runContext.Terminal,
            runContext.AppConfig);

        Assert.NotNull(ctrl);
    }

    private ProcessesControl CreateFocusableControl(int width = 120, int height = 40)
    {
        ForwardingTerminal terminal = new(runContext.Terminal);
        Screen screen               = new(terminal) { Width = width, Height = height };

        ProcessesControl ctrl = new(
            runContext.ServiceController,
            terminal,
            runContext.AppConfig) {
            Width  = width,
            Height = height
        };

        screen.Controls.Add(ctrl);
        ctrl.Load();
        ctrl.Resize();
        ctrl.SetFocus();

        return ctrl;
    }

    public void Dispose() => Control.RedrawEnabled = true;

    [Fact]
    public void Draw_Shows_ProcessInfoControls_Menu_Labels()
    {
        ProcessesControl ctrl = new(
            runContext.ServiceController,
            runContext.Terminal,
            runContext.AppConfig) {
            Width  = 160,
            Height = 40
        };

        ctrl.Load();
        ctrl.Resize();
        ctrl.Draw();

        string output = string.Concat(runContextHelper.terminal.Invocations
            .Where(invocation => invocation.Method.Name == "Write"
                && invocation.Arguments.Count == 1
                && invocation.Arguments[0] is string)
            .Select(invocation => (string)invocation.Arguments[0]!));

        Assert.Contains("SELECT", output);
        Assert.Contains("DETAIL", output);
        Assert.Contains("THREADS", output);
        Assert.Contains("MODULES", output);
        Assert.Contains("HANDLES", output);

        ctrl.Unload();
        MockInvocationsHelper.WriteInvocations(runContextHelper.terminal.Invocations, outputHelper);
    }

    private static ConsoleKeyInfo EndTaskKey => new(
        'k',
        ConsoleKey.K,
        false,
        false,
        false);

    [Fact]
    public void Enter_In_The_Filter_Dialog_Applies_The_Filter()
    {
        ProcessesControl ctrl = CreateFocusableControl();
        RaiseSnapshotUpdated(runContext.ServiceController, BuildSnapshot(1111, 2222));
        Press(ctrl, FilterKey);

        Assert.True(ctrl.ProcessControl.IsFilterDialogVisible);
        Assert.False(Control.RedrawEnabled);

        Type(ctrl, "proc2222");
        Press(ctrl, ControlHelper.GetConsoleKeyInfo(ConsoleKey.Enter));

        Assert.False(ctrl.ProcessControl.IsFilterDialogVisible);
        Assert.True(Control.RedrawEnabled);
        Assert.Equal("proc2222", ctrl.ProcessControl.FilterText);
        Assert.Equal(2222, ctrl.ProcessControl.SelectedProcessId);

        ctrl.Unload();
    }

    [Fact]
    public void Enter_On_Sort_Menu_Changes_Sort_And_Closes_Menu()
    {
        ProcessesControl ctrl = CreateFocusableControl();
        RaiseSnapshotUpdated(runContext.ServiceController, BuildSnapshot(1111, 2222));
        bool handled = false;
        ctrl.KeyPressed(SortKey, ref handled);

        // Should move from PROCESS to PID sort column.
        handled = false;
        ctrl.KeyPressed(ControlHelper.GetConsoleKeyInfo(ConsoleKey.DownArrow), ref handled);
        handled = false;
        ctrl.KeyPressed(ControlHelper.GetConsoleKeyInfo(ConsoleKey.Enter), ref handled);

        Assert.Equal(Statistics.Pid, runContext.AppConfig.SortColumn);
        Assert.False(ctrl.ProcessControl.IsSortSelectionActive);
        Assert.True(ctrl.ProcessControl.HasFocus);

        ctrl.Unload();
    }

    [Fact]
    public void Escape_Clears_The_Filter()
    {
        ProcessesControl ctrl = CreateFocusableControl();
        ctrl.ProcessControl.FilterText = "proc2222";
        RaiseSnapshotUpdated(runContext.ServiceController, BuildSnapshot(1111, 2222));
        runContextHelper.terminal.Invocations.Clear();
        bool handled = Press(ctrl, ControlHelper.GetConsoleKeyInfo(ConsoleKey.Escape));

        Assert.True(handled);
        Assert.Empty(ctrl.ProcessControl.FilterText);
        Assert.Contains("Process 1111", CapturedOutput());

        // The process the filter found stays selected.
        Assert.Equal(2222, ctrl.ProcessControl.SelectedProcessId);

        ctrl.Unload();
    }

    [Fact]
    public void Escape_In_The_Filter_Dialog_Keeps_The_Previous_Filter()
    {
        ProcessesControl ctrl = CreateFocusableControl();
        ctrl.ProcessControl.FilterText = "proc2222";
        RaiseSnapshotUpdated(runContext.ServiceController, BuildSnapshot(1111, 2222));

        Press(ctrl, FilterKey);
        Type(ctrl, "x");
        Press(ctrl, ControlHelper.GetConsoleKeyInfo(ConsoleKey.Escape));

        Assert.False(ctrl.ProcessControl.IsFilterDialogVisible);
        Assert.Equal("proc2222", ctrl.ProcessControl.FilterText);

        ctrl.Unload();
    }

    [Fact]
    public void Escape_With_The_Sort_Menu_Open_Closes_The_Menu_And_Keeps_The_Filter()
    {
        ProcessesControl ctrl = CreateFocusableControl();
        ctrl.ProcessControl.FilterText = "proc2222";
        RaiseSnapshotUpdated(runContext.ServiceController, BuildSnapshot(1111, 2222));

        Press(ctrl, SortKey);
        Press(ctrl, ControlHelper.GetConsoleKeyInfo(ConsoleKey.Escape));

        Assert.False(ctrl.ProcessControl.IsSortSelectionActive);
        Assert.Equal("proc2222", ctrl.ProcessControl.FilterText);

        ctrl.Unload();
    }

    private static ConsoleKeyInfo FilterKey => new(
        'f',
        ConsoleKey.F,
        false,
        false,
        false);

    [Fact]
    public void Filter_Matches_A_Process_Id()
    {
        ProcessesControl ctrl = CreateFocusableControl();

        RaiseSnapshotUpdated(runContext.ServiceController, new SystemSnapshot {
            Processes = new ProcessInfo {
                Metrics = new ProcessMetrics {
                    Entries = [
                        new ProcessEntry { Pid = 1111, ProcessName = "alpha", FileDescription = "Alpha", CpuTimePercent = 0.9 },
                        new ProcessEntry { Pid = 2222, ProcessName = "beta",  FileDescription = "Beta",  CpuTimePercent = 0.1 },
                    ],
                },
            },
        });

        ctrl.ProcessControl.FilterText = "2222";
        ctrl.Draw();

        Assert.Equal(2222, ctrl.ProcessControl.SelectedProcessId);

        ctrl.ProcessControl.FilterText = "222";
        ctrl.Draw();

        Assert.Equal(-1, ctrl.ProcessControl.SelectedProcessId);

        ctrl.Unload();
    }

    [Fact]
    public void Footer_Shows_Sort_And_Scroll_Hints()
    {
        ProcessesControl ctrl = CreateFocusableControl();
        RaiseSnapshotUpdated(runContext.ServiceController, BuildSnapshot(1111, 2222));
        runContextHelper.terminal.Invocations.Clear();

        ctrl.Draw();

        runContextHelper.terminal.Verify(t => t.Write(It.Is<string>(s => AnsiTestHelper.StripColours(s).Contains(DefaultFooterText))), Times.AtLeastOnce);
        runContextHelper.terminal.Verify(t => t.Write(It.Is<string>(s => s.Contains("Sort Asc: a"))), Times.Never);

        ctrl.Unload();
    }

    [Fact]
    public void Footer_Shows_The_Clear_Hint_Only_While_Filtered()
    {
        ProcessesControl ctrl = CreateFocusableControl();
        RaiseSnapshotUpdated(runContext.ServiceController, BuildSnapshot(1111, 2222));
        runContextHelper.terminal.Invocations.Clear();

        ctrl.Draw();

        Assert.Contains(DefaultFooterText, VisibleOutput());
        Assert.DoesNotContain("esc Clear Filter", VisibleOutput());

        ctrl.ProcessControl.FilterText = "proc";
        runContextHelper.terminal.Invocations.Clear();
        ctrl.Draw();

        Assert.Contains(FilteredFooterText, VisibleOutput());

        ctrl.Unload();
    }

    [Fact]
    public void F_Key_No_Longer_Freezes_The_List()
    {
        ProcessesControl ctrl = CreateFocusableControl();
        RaiseSnapshotUpdated(runContext.ServiceController, BuildSnapshot(1111, 2222));

        Press(ctrl, FilterKey);
        Press(ctrl, ControlHelper.GetConsoleKeyInfo(ConsoleKey.Escape));

        runContextHelper.terminal.Invocations.Clear();
        RaiseSnapshotUpdated(runContext.ServiceController, BuildSnapshot(1111, 2222, 3333));

        Assert.Contains("Process 3333", CapturedOutput());

        ctrl.Unload();
    }

    [Fact]
    public void Initial_Selection_Syncs_To_ProcessInfoControl()
    {
        ProcessesControl ctrl = new(
            runContext.ServiceController,
            runContext.Terminal,
            runContext.AppConfig) {
            Width  = 160,
            Height = 40
        };

        ctrl.Load();
        ctrl.Resize();

        RaiseSnapshotUpdated(runContext.ServiceController, BuildSnapshot(1111, 2222));

        Assert.Equal(1111, ctrl.ProcessControl.SelectedProcessId);
        Assert.Equal(1111, ctrl.ProcessInfoControl.SelectedProcessId);

        ctrl.Unload();
    }

    [Fact]
    public void Leaving_ProcessInfoControl_Resets_Menu_To_Detail()
    {
        ProcessesControl ctrl = CreateFocusableControl();
        RaiseSnapshotUpdated(runContext.ServiceController, BuildSnapshot(1111, 2222));

        bool handled = false;
        ctrl.KeyPressed(ControlHelper.GetConsoleKeyInfo(ConsoleKey.RightArrow), ref handled);
        ctrl.ProcessInfoControl.SelectMenuItemForTests(2);

        Assert.False(ctrl.ProcessInfoControl.IsDetailActiveForTests);

        // Step into MODULES tab and then back to menu.
        handled = false;
        ctrl.KeyPressed(ControlHelper.GetConsoleKeyInfo(ConsoleKey.RightArrow), ref handled);
        handled = false;
        ctrl.KeyPressed(ControlHelper.GetConsoleKeyInfo(ConsoleKey.LeftArrow), ref handled);

        Assert.True(ctrl.ProcessInfoControl.HasFocus);
        Assert.False(ctrl.ProcessInfoControl.IsDetailActiveForTests);

        // The LeftArrow leaves ProcessInfoControl.
        handled = false;
        ctrl.KeyPressed(ControlHelper.GetConsoleKeyInfo(ConsoleKey.LeftArrow), ref handled);

        Assert.True(ctrl.ProcessControl.HasFocus);
        Assert.True(ctrl.ProcessInfoControl.IsDetailActiveForTests);
        Assert.Equal(0, ctrl.ProcessInfoControl.SelectedMenuIndexForTests);

        ctrl.Unload();
    }

    [Fact]
    public void LeftArrow_Walks_Back_Out_Through_ProcessInfoControls_Own_Menu_To_ProcessControl()
    {
        ProcessesControl ctrl = CreateFocusableControl();

        bool handled = false;
        ctrl.KeyPressed(ControlHelper.GetConsoleKeyInfo(ConsoleKey.RightArrow), ref handled);
        Assert.True(handled);

        // A second RightArrow moves focus from ProcessInfoControl's own menu into whichever tab
        // is active (DETAIL, by default).
        handled = false;
        ctrl.KeyPressed(ControlHelper.GetConsoleKeyInfo(ConsoleKey.RightArrow), ref handled);
        Assert.True(handled);

        // LeftArrow back to the ProcessInfoControl menu.
        handled = false;
        ctrl.KeyPressed(ControlHelper.GetConsoleKeyInfo(ConsoleKey.LeftArrow), ref handled);
        Assert.True(handled);
        Assert.True(ctrl.ProcessInfoControl.HasFocus);

        // Second LeftArrow bubbles out to ProcessesControl.
        handled = false;
        ctrl.KeyPressed(ControlHelper.GetConsoleKeyInfo(ConsoleKey.LeftArrow), ref handled);
        Assert.True(handled);
        Assert.True(ctrl.ProcessControl.HasFocus);

        ctrl.Unload();
    }

    [Theory]
    [InlineData(ConsoleKey.RightArrow)]
    [InlineData(ConsoleKey.LeftArrow)]
    public void Left_Right_Arrows_Do_Not_Leave_Open_Sort_Menu(ConsoleKey key)
    {
        ProcessesControl ctrl = CreateFocusableControl();
        RaiseSnapshotUpdated(runContext.ServiceController, BuildSnapshot(1111, 2222));

        bool handled = false;
        ctrl.KeyPressed(SortKey, ref handled);

        handled = false;
        ctrl.KeyPressed(ControlHelper.GetConsoleKeyInfo(key), ref handled);

        Assert.True(handled);
        Assert.True(ctrl.ProcessControl.IsSortSelectionActive);
        Assert.True(ctrl.ProcessControl.HasFocus);
        Assert.False(ctrl.ProcessInfoControl.HasFocus);

        ctrl.Unload();
    }

    private static bool Press(ProcessesControl ctrl, ConsoleKeyInfo keyInfo)
    {
        bool handled = false;
        ctrl.KeyPressed(keyInfo, ref handled);
        return handled;
    }

    private static void RaiseSnapshotUpdated(ServiceController serviceController, SystemSnapshot snapshot)
    {
        FieldInfo? field = typeof(ServiceController).GetField(
            "SystemSnapshotUpdated", BindingFlags.NonPublic | BindingFlags.Instance);

        MulticastDelegate? handler = (MulticastDelegate?)field!.GetValue(serviceController);
        handler?.DynamicInvoke(serviceController, new SystemSnapshotEventArgs(snapshot));
    }

    [Fact]
    public void Resize_Splits_Sixty_Forty_Top_To_Bottom_At_Full_Width()
    {
        const int width  = 120;
        const int height = 40;

        ProcessesControl ctrl = new(
            runContext.ServiceController,
            runContext.Terminal,
            runContext.AppConfig) {
            Width  = width,
            Height = height
        };

        ctrl.Load();
        ctrl.Resize();

        Assert.Equal(width, ctrl.ProcessControl.Width);
        Assert.Equal(width, ctrl.ProcessInfoControl.Width);

        Assert.Equal(ctrl.Y, ctrl.ProcessControl.Y);
        Assert.Equal((int)(height * 0.6), ctrl.ProcessControl.Height);

        // Should be stacked directly below processControl, with no gap or overlap.
        Assert.Equal(ctrl.ProcessControl.Y + ctrl.ProcessControl.Height, ctrl.ProcessInfoControl.Y);
        Assert.Equal(height - ctrl.ProcessControl.Height, ctrl.ProcessInfoControl.Height);

        ctrl.Unload();
    }

    [Fact]
    public void RightArrow_On_ProcessControl_Moves_Focus_Into_ProcessInfoControl()
    {
        ProcessesControl ctrl = CreateFocusableControl();

        Assert.True(ctrl.ProcessControl.HasFocus);

        bool handled = false;
        ctrl.KeyPressed(ControlHelper.GetConsoleKeyInfo(ConsoleKey.RightArrow), ref handled);

        Assert.True(handled);
        Assert.True(ctrl.ProcessInfoControl.HasFocus);

        ctrl.Unload();
    }

    [Fact]
    public void Right_Arrow_With_The_Confirmation_Open_Stays_In_The_Dialog()
    {
        ProcessOperationsFake processOperations = new();
        runContext.ServiceController.AddService(new ProcessService(processOperations));

        ProcessesControl ctrl = CreateFocusableControl();
        RaiseSnapshotUpdated(runContext.ServiceController, BuildSnapshot(1111, 2222));

        Press(ctrl, EndTaskKey);
        bool handled = Press(ctrl, ControlHelper.GetConsoleKeyInfo(ConsoleKey.RightArrow));

        Assert.True(handled);
        Assert.True(ctrl.ProcessControl.IsEndTaskDialogVisible);
        Assert.False(ctrl.ProcessInfoControl.HasFocus);

        Press(ctrl, ControlHelper.GetConsoleKeyInfo(ConsoleKey.Enter));

        Assert.Empty(processOperations.EndedPids);

        ctrl.Unload();
    }

    [Fact]
    public void Right_Arrow_With_The_Filter_Dialog_Open_Stays_In_The_Dialog()
    {
        ProcessesControl ctrl = CreateFocusableControl();
        RaiseSnapshotUpdated(runContext.ServiceController, BuildSnapshot(1111, 2222));

        Press(ctrl, FilterKey);
        bool handled = Press(ctrl, ControlHelper.GetConsoleKeyInfo(ConsoleKey.RightArrow));

        Assert.True(handled);
        Assert.True(ctrl.ProcessControl.IsFilterDialogVisible);
        Assert.True(ctrl.ProcessControl.HasFocus);
        Assert.False(ctrl.ProcessInfoControl.HasFocus);

        ctrl.Unload();
    }

    [Fact]
    public void Selection_Change_Catches_Up_When_Focus_Leaves_ProcessInfoControl()
    {
        ProcessesControl ctrl = CreateFocusableControl();

        RaiseSnapshotUpdated(runContext.ServiceController, BuildSnapshot((1111, 0.9), (2222, 0.1)));

        bool handled = false;
        ctrl.KeyPressed(ControlHelper.GetConsoleKeyInfo(ConsoleKey.RightArrow), ref handled);

        // 1111 exits, so the grid's selection falls back to its row, now 2222.
        RaiseSnapshotUpdated(runContext.ServiceController, BuildSnapshot((2222, 0.9), (3333, 0.1)));
        Assert.Equal(1111, ctrl.ProcessInfoControl.SelectedProcessId);

        // Step out using left arrow navigation to ProcessControl.
        handled = false;
        ctrl.KeyPressed(ControlHelper.GetConsoleKeyInfo(ConsoleKey.LeftArrow), ref handled);
        handled = false;
        ctrl.KeyPressed(ControlHelper.GetConsoleKeyInfo(ConsoleKey.LeftArrow), ref handled);

        Assert.True(ctrl.ProcessControl.HasFocus);
        Assert.Equal(2222, ctrl.ProcessInfoControl.SelectedProcessId);

        ctrl.Unload();
    }

    [Fact]
    public void Selection_Change_Is_Ignored_While_ProcessInfoControl_Has_Focus()
    {
        ProcessesControl ctrl = CreateFocusableControl();
        RaiseSnapshotUpdated(runContext.ServiceController, BuildSnapshot((1111, 0.9), (2222, 0.1)));
        Assert.Equal(1111, ctrl.ProcessInfoControl.SelectedProcessId);

        bool handled = false;
        ctrl.KeyPressed(ControlHelper.GetConsoleKeyInfo(ConsoleKey.RightArrow), ref handled);
        Assert.True(ctrl.ProcessInfoControl.HasFocus);

        // 1111 exits, so the grid's selection falls back to its row, now 2222, with no key press
        // involved.
        RaiseSnapshotUpdated(runContext.ServiceController, BuildSnapshot((2222, 0.9), (3333, 0.1)));

        Assert.Equal(2222, ctrl.ProcessControl.SelectedProcessId);
        Assert.Equal(1111, ctrl.ProcessInfoControl.SelectedProcessId);

        ctrl.Unload();
    }

    [Fact]
    public void Selection_Falls_Back_To_Its_Row_When_The_Process_Exits()
    {
        ProcessesControl ctrl = CreateFocusableControl();
        RaiseSnapshotUpdated(runContext.ServiceController, BuildSnapshot((1111, 0.9), (2222, 0.5), (3333, 0.1)));
        Press(ctrl, ControlHelper.GetConsoleKeyInfo(ConsoleKey.DownArrow));

        RaiseSnapshotUpdated(runContext.ServiceController, BuildSnapshot((1111, 0.9), (3333, 0.5), (4444, 0.1)));

        Assert.Equal(3333, ctrl.ProcessControl.SelectedProcessId);

        ctrl.Unload();
    }

    [Fact]
    public void Selection_Follows_Its_Process_When_The_List_Re_Sorts()
    {
        ProcessesControl ctrl = CreateFocusableControl();

        RaiseSnapshotUpdated(runContext.ServiceController, BuildSnapshot((1111, 0.9), (2222, 0.5), (3333, 0.1)));
        Press(ctrl, ControlHelper.GetConsoleKeyInfo(ConsoleKey.DownArrow));
        Assert.Equal(2222, ctrl.ProcessInfoControl.SelectedProcessId);

        RaiseSnapshotUpdated(runContext.ServiceController, BuildSnapshot((3333, 0.9), (1111, 0.5), (2222, 0.1)));

        // The details pane stays on the same process too, rather than reloading another.
        Assert.Equal(2222, ctrl.ProcessControl.SelectedProcessId);
        Assert.Equal(2222, ctrl.ProcessInfoControl.SelectedProcessId);

        ctrl.Unload();
    }

    [Fact]
    public void Selection_Scrolls_Into_View_When_Its_Process_Moves_Off_Screen()
    {
        ProcessesControl ctrl = CreateFocusableControl();

        (int pid, double cpu)[] entries = Enumerable.Range(0, 60).Select(i => (1000 + i, 1.0 - i * 0.01)).ToArray();
        RaiseSnapshotUpdated(runContext.ServiceController, BuildSnapshot(entries));
        Assert.Equal(1000, ctrl.ProcessControl.SelectedProcessId);

        // 1000 drops from the top of the list to the bottom, well below the visible rows.
        entries[0] = (1000, 0.0);
        runContextHelper.terminal.Invocations.Clear();
        RaiseSnapshotUpdated(runContext.ServiceController, BuildSnapshot(entries));

        Assert.Equal(1000, ctrl.ProcessControl.SelectedProcessId);
        Assert.Contains("Process 1000", CapturedOutput());

        ctrl.Unload();
    }

    private static ConsoleKeyInfo SortKey => new(
        's',
        ConsoleKey.S,
        false,
        false,
        false);

    [Fact]
    public void Starts_With_The_Sort_From_The_Settings()
    {
        runContext.AppConfig.SortColumn    = Statistics.Mem;
        runContext.AppConfig.SortAscending = true;

        ProcessesControl ctrl = CreateFocusableControl();

        Assert.Equal(Statistics.Mem, ctrl.ProcessControl.SortColumn);
        Assert.True(ctrl.ProcessControl.SortAscending);

        ctrl.Unload();
    }

    [Fact]
    public void S_Key_Toggles_Sort_Menu()
    {
        ProcessesControl ctrl = CreateFocusableControl();
        RaiseSnapshotUpdated(runContext.ServiceController, BuildSnapshot(1111, 2222));
        runContextHelper.terminal.Invocations.Clear();

        bool handled = false;
        ctrl.KeyPressed(SortKey, ref handled);

        Assert.True(handled);
        Assert.True(ctrl.ProcessControl.IsSortSelectionActive);
        Assert.True(ctrl.ProcessControl.HasFocus);
        runContextHelper.terminal.Verify(t => t.Write(It.Is<string>(s => s.Contains("SORT BY"))), Times.AtLeastOnce);

        handled = false;
        ctrl.KeyPressed(SortKey, ref handled);

        Assert.True(handled);
        Assert.False(ctrl.ProcessControl.IsSortSelectionActive);

        ctrl.Unload();
    }

    [Fact]
    public void Title_Puts_The_Filter_Before_A_Hosts_Header_Text()
    {
        ProcessesControl ctrl = CreateFocusableControl();
        ctrl.ProcessControl.HeaderText = "Top CPU Processes";
        ctrl.ProcessControl.FilterText = "proc2222";
        RaiseSnapshotUpdated(runContext.ServiceController, BuildSnapshot(1111, 2222));
        runContextHelper.terminal.Invocations.Clear();

        ctrl.Draw();

        string output = CapturedOutput();
        int filterAt  = output.IndexOf(" Filter: proc2222 (1) ", StringComparison.Ordinal);

        Assert.True(filterAt >= 0);
        Assert.True(filterAt < output.IndexOf(" Top CPU Processes ", StringComparison.Ordinal));

        ctrl.Unload();
    }

    [Fact]
    public void Title_Shows_The_Filter_With_The_Match_Count()
    {
        ProcessesControl ctrl = CreateFocusableControl();
        ctrl.ProcessControl.FilterText = "proc2222";
        RaiseSnapshotUpdated(runContext.ServiceController, BuildSnapshot(1111, 2222));
        runContextHelper.terminal.Invocations.Clear();

        ctrl.Draw();

        Assert.Contains(" Filter: proc2222 (1 of 2) ", CapturedOutput());

        ctrl.Unload();
    }

    private static void Type(ProcessesControl ctrl, string text)
    {
        foreach (char ch in text) {
            Press(ctrl, new ConsoleKeyInfo(
                ch,
                0,
                false,
                false,
                false));
        }
    }

    private string VisibleOutput() => AnsiTestHelper.StripColours(CapturedOutput());

    [Fact]
    public void Z_Key_Shows_Frozen_In_The_Title_Alongside_The_Filter()
    {
        ProcessesControl ctrl = CreateFocusableControl();
        ctrl.ProcessControl.FilterText = "proc";
        RaiseSnapshotUpdated(runContext.ServiceController, BuildSnapshot(1111, 2222));
        runContextHelper.terminal.Invocations.Clear();

        Press(ctrl, new ConsoleKeyInfo(
            'z',
            ConsoleKey.Z,
            false,
            false,
            false));

        Assert.Contains(" Frozen · Filter: proc (2 of 2) ", CapturedOutput());

        RaiseSnapshotUpdated(runContext.ServiceController, BuildSnapshot((1111, 0.1), (2222, 0.9)));

        Assert.Equal(1111, ctrl.ProcessControl.SelectedProcessId);

        ctrl.Unload();
    }
}
