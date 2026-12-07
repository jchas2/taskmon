using System.Drawing;
using System.Reflection;
using Task.Monitor.Configuration;
using Task.Monitor.Gui.Controls.Cpu;
using Task.Monitor.Gui.Controls.Disk;
using Task.Monitor.Gui.Controls.Gpu;
using Task.Monitor.Gui.Controls.Health;
using Task.Monitor.Gui.Controls.Network;
using Task.Monitor.Gui.Controls.Processes;
using Task.Monitor.Gui.Controls.Summary2;
using Task.Monitor.Gui.Controls.Summary2.Layout;
using Task.Monitor.Gui.Controls.Thermals;
using Task.Monitor.System.Configuration;
using Task.Monitor.System.Controls;
using Task.Monitor.System.Controls.Chart;
using Task.Monitor.System.Controls.Metre;
using Task.Monitor.System.Screens;
using Task.Monitor.System.Services;
using Task.Monitor.System.Services.Cpu;
using Task.Monitor.System.Services.Disk;
using Task.Monitor.System.Services.Gpu;
using Task.Monitor.System.Services.Network;
using Task.Monitor.System.Services.Power;
using Task.Monitor.System.Services.Process;
using Task.Monitor.System.Tests.Controls;
using Task.Monitor.Tests.Common;
using Xunit.Abstractions;

namespace Task.Monitor.Tests.Gui.Controls.Summary2;

public sealed class SummaryControl2Tests
{
    private readonly ITestOutputHelper outputHelper;
    private readonly RunContextHelper  runContextHelper;
    private readonly RunContext        runContext;

    public SummaryControl2Tests(ITestOutputHelper outputHelper)
    {
        this.outputHelper = outputHelper;
        runContextHelper  = new RunContextHelper();
        runContext        = runContextHelper.GetRunContext();
    }

    [Fact]
    public void An_Unchanged_Default_Keeps_The_Same_Pane_Controls_Across_Reloads()
    {
        SummaryControl2 ctrl = new(
            runContext.ServiceController,
            runContext.Terminal,
            runContext.AppConfig);

        ctrl.Load();
        List<Control> before = ctrl.Controls.ToList();
        ctrl.Unload();

        ctrl.Load();
        Assert.Equal(before, ctrl.Controls.ToList());

        ctrl.Unload();
    }

    [Fact]
    public void A_Changed_Default_Layout_Is_Picked_Up_On_The_Next_Load()
    {
        SummaryControl2 ctrl = new(
            runContext.ServiceController,
            runContext.Terminal,
            runContext.AppConfig) {
            Width  = 120,
            Height = 40
        };

        // Loads "Taskmon Essentials 1" by default, 7 charts, metres and lists + the process list
        ctrl.Load();
        Assert.Equal(8, ctrl.Controls.Count); 
        ctrl.Unload();

        runContext.AppConfig.DefaultLayout =
            runContext.AppConfig.Layouts.Single(l => l.Name == "Classic Monitoring 1");

        ctrl.Load();
        Assert.Equal(4, ctrl.Controls.Count); // CpuCores, the process list, the memory and virtual memory metres

        // The new panes are live - exactly one ProcessControl subscription, none left over from before.
        MulticastDelegate? handler = (MulticastDelegate?)typeof(ServiceController)
            .GetField("SystemSnapshotUpdated", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(runContext.ServiceController);

        Assert.Equal(1, handler!.GetInvocationList().Count(d => d.Target?.GetType().Name == "ProcessControl"));

        ctrl.Unload();
    }

    [Fact]
    public void A_Fixed_Tree_Ignores_The_Default_Layout()
    {
        LayoutTree<SummaryPane> fixedTree = new(new SummaryPane(PaneControlType.CpuMetre));
        fixedTree.Split(fixedTree.RootId, Orientation.Column, new SummaryPane(PaneControlType.Process));

        SummaryControl2 ctrl = new(
            runContext.ServiceController,
            runContext.Terminal,
            runContext.AppConfig,
            fixedTree) {
            Width  = 60,
            Height = 30
        };

        ctrl.Load();

        Assert.Single(ctrl.Controls.OfType<MetreControl>());
        Assert.Single(ctrl.Controls.OfType<Task.Monitor.Gui.Controls.Processes.ProcessControl>());
        Assert.Equal(2, ctrl.PaneControls.Count);

        ctrl.Unload();
    }

    [Fact]
    public void A_Process_Pane_Does_Not_Follow_The_Selected_Item()
    {
        // The top row stays selected as the list re-sorts, so the pane always shows its top consumer.
        LayoutTree<SummaryPane> tree = new(new SummaryPane(PaneControlType.Process));

        SummaryControl2 ctrl = new(
            runContext.ServiceController,
            runContext.Terminal,
            runContext.AppConfig,
            tree);

        ProcessControl processes = Assert.IsType<ProcessControl>(ctrl.PaneControls.Values.Single());

        Assert.False(processes.FollowSelectedItem);
    }

    [Fact]
    public void A_Process_Pane_Takes_Its_Columns_And_Sort_From_The_Layout()
    {
        // A SUMMARY process list takes its columns and sort from the layout ini file, The PROCESSES view's
        // settings in taskmon.ini must never apply to it.
        
        runContext.AppConfig.SortColumn     = Statistics.Pid;
        runContext.AppConfig.SortAscending  = false;
        runContext.AppConfig.VisibleColumns = Statistics.User;

        LayoutTree<SummaryPane> tree = new(new SummaryPane(
            PaneControlType.Process,
            Statistics.Process | Statistics.Pid | Statistics.Mem,
            Statistics.Gpu,
            SortAscending: true));

        SummaryControl2 ctrl     = new(
            runContext.ServiceController,
            runContext.Terminal,
            runContext.AppConfig,
            tree);

        ProcessControl processes = Assert.IsType<ProcessControl>(ctrl.PaneControls.Values.Single());

        Assert.Equal(Statistics.Gpu, processes.SortColumn);
        Assert.True(processes.SortAscending);

        // The sort column is shown even though the layout's columns leave it out.
        Assert.Equal(Statistics.Process | Statistics.Pid | Statistics.Mem | Statistics.Gpu, processes.VisibleColumnsOverride);
    }

    [Fact]
    public void A_Process_Pane_Without_Columns_Or_Sort_Uses_The_Summary_Defaults()
    {
        runContext.AppConfig.SortColumn     = Statistics.Pid;
        runContext.AppConfig.SortAscending  = true;
        runContext.AppConfig.VisibleColumns = Statistics.User;

        LayoutTree<SummaryPane> tree = new(new SummaryPane(PaneControlType.Process));

        SummaryControl2 ctrl         = new(
            runContext.ServiceController,
            runContext.Terminal,
            runContext.AppConfig,
            tree);

        ProcessControl processes     = Assert.IsType<ProcessControl>(ctrl.PaneControls.Values.Single());

        Assert.Equal(SummaryControl2.DefaultProcessSort, processes.SortColumn);
        Assert.False(processes.SortAscending);
        Assert.Equal(SummaryControl2.DefaultProcessColumns, processes.VisibleColumnsOverride);
    }

    [Fact]
    public void Builds_A_Cpu_Metre_Pane()
    {
        LayoutTree<SummaryPane> tree = new(new SummaryPane(PaneControlType.CpuMetre));
        TestLayouts.Use(runContext.AppConfig, SummaryControlLayout.FromTree("Cpu Metre Pane Test", tree));

        SummaryControl2 ctrl = new(
            runContext.ServiceController,
            runContext.Terminal,
            runContext.AppConfig) {
            Width  = 120,
            Height = 40
        };

        ctrl.Load();

        Assert.Single(ctrl.Controls.OfType<MetreControl>());

        ctrl.Unload();
    }

    [Fact]
    public void Builds_A_Health_Pane_With_Only_The_Resources_List()
    {
        LayoutTree<SummaryPane> tree = new(new SummaryPane(PaneControlType.Health));
        TestLayouts.Use(runContext.AppConfig, SummaryControlLayout.FromTree("Health Pane Test", tree));

        SummaryControl2 ctrl = new(
            runContext.ServiceController,
            runContext.Terminal,
            runContext.AppConfig) {
            Width  = 120,
            Height = 40
        };

        ctrl.Load();
        HealthControl health = Assert.Single(ctrl.Controls.OfType<HealthControl>());

        Assert.False(health.ShowCausesAndEvents);
        Assert.False(health.TabStop);

        ctrl.Unload();
    }

    [Fact]
    public void Builds_A_Power_Pane()
    {
        LayoutTree<SummaryPane> tree = new(new SummaryPane(PaneControlType.Power));
        TestLayouts.Use(runContext.AppConfig, SummaryControlLayout.FromTree("Power Pane Test", tree));

        SummaryControl2 ctrl = new(
            runContext.ServiceController,
            runContext.Terminal,
            runContext.AppConfig) {
            Width  = 120,
            Height = 40
        };

        ctrl.Load();
        PowerControl power = Assert.Single(ctrl.Controls.OfType<PowerControl>());

        Assert.False(power.TabStop);

        ctrl.Unload();
    }

#if __APPLE__
    [Fact]
    public void Builds_Gpu_And_Npu_Chart_Panes_Side_By_Side()
    {
        LayoutTree<SummaryPane> tree = new(new SummaryPane(PaneControlType.Gpu));
        tree.Split(tree.RootId, Orientation.Row, new SummaryPane(PaneControlType.Npu));

        TestLayouts.Use(runContext.AppConfig, SummaryControlLayout.FromTree("Npu Chart Test", tree));

        SummaryControl2 ctrl = new(
            runContext.ServiceController,
            runContext.Terminal,
            runContext.AppConfig) {
            Width  = 120,
            Height = 40
        };

        ctrl.Load();

        Assert.Equal(["GPU", "NPU"], ctrl.Controls.OfType<Chart>().Select(chart => chart.Text).Order());

        ctrl.Unload();
    }
#endif

    private string CapturedOutput() =>
        string.Concat(runContextHelper.terminal.Invocations
            .Where(invocation => invocation.Method.Name == "Write"
                && invocation.Arguments.Count == 1
                && invocation.Arguments[0] is string)
            .Select(invocation => (string)invocation.Arguments[0]!));

    // Only the Cpu chart has data in a Cpu-only snapshot, so the total is the Cpu chart's count.
    private static int ChartSampleCount(SummaryControl2 ctrl) =>
        ctrl.PaneControls.Values.OfType<Chart>().Sum(chart => chart.DataCount);

    [Fact]
    public void Chart_Panes_Pick_Up_A_Changed_Grid_Setting_On_The_Next_Load()
    {
        SummaryControl2 ctrl = new(
            runContext.ServiceController,
            runContext.Terminal,
            runContext.AppConfig) {
            Width  = 120,
            Height = 40
        };

        runContext.AppConfig.ShowLargeMetreGrid = false;
        ctrl.Load();

        Assert.NotEmpty(ctrl.Controls.OfType<Chart>());
        Assert.All(ctrl.Controls.OfType<Chart>(), chart => Assert.False(chart.ShowGrid));

        ctrl.Unload();
        runContext.AppConfig.ShowLargeMetreGrid = true;
        ctrl.Load();

        Assert.All(ctrl.Controls.OfType<Chart>(), chart => Assert.True(chart.ShowGrid));

        ctrl.Unload();
    }

    [Fact]
    public void Constructor_With_Valid_Args_Initialises_Successfully()
    {
        SummaryControl2 ctrl = new(
            runContext.ServiceController,
            runContext.Terminal,
            runContext.AppConfig);

        Assert.NotNull(ctrl);
    }

    [Fact]
    public void CpuCores_And_Empty_Panes_Take_The_Theme_Border_Colour()
    {
        Color chartBorder = ColorTranslator.FromHtml("#404040");

        ConfigSection themeSection = new("Summary Border Theme");
        themeSection.Add(Task.Monitor.Configuration.Constants.Keys.ChartBorderForeground, "#404040");
        runContext.AppConfig.Theme.Update(themeSection);

        LayoutTree<SummaryPane> tree = new(new SummaryPane(PaneControlType.CpuCores));
        tree.Split(tree.RootId, Orientation.Row, SummaryPane.Empty);

        TestLayouts.Use(runContext.AppConfig, SummaryControlLayout.FromTree("CpuCores Border Test", tree));

        SummaryControl2 ctrl = new(
            runContext.ServiceController,
            runContext.Terminal,
            runContext.AppConfig) {
            Width  = 120,
            Height = 40
        };

        ctrl.Load();

        Assert.Single(ctrl.Controls.OfType<CpuCoresControl>());
        Assert.Single(ctrl.Controls.OfType<EmptyPaneControl>());

        Assert.All(ctrl.Controls, pane =>
            Assert.Equal(chartBorder.ToArgb(), pane.BorderColour.ToArgb()));

        ctrl.Unload();
    }

    private static SystemSnapshot CpuSnapshot() => new() {
        Cpu = new CpuInfo {
            Metrics = new CpuMetrics {
                CpuPercentKernelTime = 0.1,
                CpuPercentUserTime   = 0.2
            }
        }
    };

    [Fact]
    public void Draws_The_Example_Trees_Chart_Titles_And_Process_Header()
    {
        SummaryControl2 ctrl = new(
            runContext.ServiceController,
            runContext.Terminal,
            runContext.AppConfig) {
            Width  = 120,
            Height = 40
        };

        ctrl.Load();
        ctrl.Resize();
        ctrl.Draw();

        string output = CapturedOutput();

        Assert.Contains("CPU", output);
        Assert.Contains("Memory", output);
        Assert.Contains("GPU", output);
        Assert.Contains("Top", output);

        ctrl.Unload();
        MockInvocationsHelper.WriteInvocations(runContextHelper.terminal.Invocations, outputHelper);
    }

    [Fact]
    public void Each_Pane_Is_Subscribed_To_Snapshot_Updates_Exactly_Once()
    {
        SummaryControl2 ctrl = new(
            runContext.ServiceController,
            runContext.Terminal,
            runContext.AppConfig) {
            Width  = 120,
            Height = 40
        };

        ctrl.Load();

        MulticastDelegate? handler = (MulticastDelegate?)typeof(ServiceController)
            .GetField("SystemSnapshotUpdated", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(runContext.ServiceController);

        Assert.Equal(1, handler!.GetInvocationList().Count(d => d.Target?.GetType().Name == "ProcessControl"));

        ctrl.Unload();

        handler = (MulticastDelegate?)typeof(ServiceController)
            .GetField("SystemSnapshotUpdated", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(runContext.ServiceController);

        Assert.Equal(0, handler?.GetInvocationList().Count(d => d.Target?.GetType().Name == "ProcessControl") ?? 0);
    }

    [Fact]
    public void Each_Snapshot_Adds_One_Chart_Sample()
    {
        runContext.AppConfig.DefaultLayout = null;

        SummaryControl2 ctrl = new(runContext.ServiceController, runContext.Terminal, runContext.AppConfig) {
            Width  = 120,
            Height = 40
        };

        ctrl.Load();
        ctrl.Resize();

        for (int i = 0; i < 3; i++) {
            RaiseSnapshotUpdated(runContext.ServiceController, CpuSnapshot());
        }

        Assert.Equal(3, ChartSampleCount(ctrl));

        ctrl.Unload();
    }

    [Fact]
    public void Feeds_A_Published_Snapshot_Into_The_Cpu_Chart()
    {
        SummaryControl2 ctrl = new(
            runContext.ServiceController,
            runContext.Terminal,
            runContext.AppConfig,
            new LayoutTree<SummaryPane>(new SummaryPane(PaneControlType.Cpu))) {
            Width  = 120,
            Height = 40
        };

        ctrl.Load();
        ctrl.Resize();

        runContext.AppConfig.ShowMetreCpuNumerically = true;

        RaiseSnapshotUpdated(runContext.ServiceController, new SystemSnapshot {
            Cpu = new CpuInfo {
                Metrics = new CpuMetrics {
                    CpuPercentKernelTime = 0.1,
                    CpuPercentUserTime   = 0.2,
                }
            }
        });

        ctrl.Draw();

        Assert.Contains("CPU 30.0%", CapturedOutput());

        ctrl.Unload();
    }

    private SummaryControl2 FocusedSummary(LayoutTree<SummaryPane> tree)
    {
        ForwardingTerminal terminal = new(runContext.Terminal);
        Screen screen               = new(terminal) { Width = 120, Height = 40 };

        SummaryControl2 ctrl = new(
            runContext.ServiceController,
            terminal,
            runContext.AppConfig,
            tree) {
            Width  = 120,
            Height = 40
        };

        screen.Controls.Add(ctrl);
        ctrl.Load();
        ctrl.Resize();
        ctrl.SetFocus();

        return ctrl;
    }

    [Fact]
    public void Focus_Redirects_To_The_First_Pane_In_Tree_Order()
    {
        ForwardingTerminal terminal = new(runContext.Terminal);
        Screen screen               = new(terminal) { Width = 120, Height = 40 };

        SummaryControl2 ctrl = new(runContext.ServiceController, terminal, runContext.AppConfig) {
            Width  = 120,
            Height = 40
        };

        screen.Controls.Add(ctrl);
        ctrl.Load();
        ctrl.Resize();
        ctrl.SetFocus();

        Assert.False(ctrl.Focused);

        bool handled = false;

        ctrl.KeyPressed(new ConsoleKeyInfo(
            '\0',
            ConsoleKey.RightArrow,
            false,
            false,
            false), ref handled);

        Assert.True(handled);

        ctrl.Unload();
    }

    [Fact]
    public void Focus_Skips_A_Health_Pane_Showing_Only_Its_Resources()
    {
        LayoutTree<SummaryPane> tree = new(new SummaryPane(PaneControlType.Health));
        (int healthId, _) = tree.Split(tree.RootId, Orientation.Row, new SummaryPane(PaneControlType.Process));

        SummaryControl2 ctrl   = FocusedSummary(tree);
        HealthControl   health = Assert.IsType<HealthControl>(ctrl.PaneControls[healthId]);

        Assert.IsType<ProcessControl>(GetFocusedPane(ctrl));

        bool handled = false;

        ctrl.KeyPressed(new ConsoleKeyInfo(
            '\0',
            ConsoleKey.LeftArrow,
            false,
            false,
            false), ref handled);

        // Nothing to its left takes focus, so Left is left for the main screen to return to the menu.
        Assert.False(handled);
        Assert.IsType<ProcessControl>(GetFocusedPane(ctrl));
        Assert.False(health.Focused);
        Assert.False(health.CausesView.Focused);

        ctrl.Unload();
    }

    private static Control? GetFocusedPane(SummaryControl2 ctrl)
    {
        MethodInfo? method = typeof(SummaryControl2).GetMethod(
            "FindFocusedPane", BindingFlags.NonPublic | BindingFlags.Instance);

        return (Control?)method!.Invoke(ctrl, null);
    }

    [Fact]
    public void Left_And_Right_Skip_An_Empty_Pane()
    {
        LayoutTree<SummaryPane> tree = new(new SummaryPane(PaneControlType.Cpu));
        (int cpuId, int rightId) = tree.Split(tree.RootId, Orientation.Row, SummaryPane.Empty);
        (_, int memoryId)        = tree.Split(rightId, Orientation.Row, new SummaryPane(PaneControlType.Memory));

        SummaryControl2 ctrl    = FocusedSummary(tree);
        bool            handled = false;

        ctrl.KeyPressed(new ConsoleKeyInfo(
            '\0',
            ConsoleKey.RightArrow,
            false,
            false,
            false), ref handled);

        Assert.True(handled);
        Assert.Same(ctrl.PaneControls[memoryId], GetFocusedPane(ctrl));

        handled = false;

        ctrl.KeyPressed(new ConsoleKeyInfo(
            '\0',
            ConsoleKey.LeftArrow,
            false,
            false,
            false), ref handled);

        Assert.True(handled);
        Assert.Same(ctrl.PaneControls[cpuId], GetFocusedPane(ctrl));

        ctrl.Unload();
    }

    [Fact]
    public void Left_And_Right_Skip_A_Pane_Too_Short_To_Draw()
    {
        LayoutTree<SummaryPane> tree = new(new SummaryPane(PaneControlType.Cpu));
        (_, int rightId)          = tree.Split(tree.RootId, Orientation.Row, new SummaryPane(PaneControlType.Gpu));
        (int gpuId, int memoryId) = tree.Split(rightId, Orientation.Row, new SummaryPane(PaneControlType.Memory));

        SummaryControl2 ctrl    = FocusedSummary(tree);
        bool            handled = false;

        // What resizing does to a pane given less height than its content needs.
        ctrl.PaneControls[gpuId].Visible = false;

        ctrl.KeyPressed(new ConsoleKeyInfo(
            '\0',
            ConsoleKey.RightArrow,
            false,
            false,
            false), ref handled);

        Assert.True(handled);
        Assert.Same(ctrl.PaneControls[memoryId], GetFocusedPane(ctrl));

        ctrl.Unload();
    }

    [Fact]
    public void Process_Header_Shows_The_Sort_Column_And_The_Total() =>
        Assert.Equal("Top GPU Processes    460 Total", SummaryControl2.ProcessHeaderText(Statistics.Gpu, 460));

    [Fact]
    public void Process_Pane_Populates_Rows_From_A_Published_Snapshot()
    {
        SummaryControl2 ctrl = new(
            runContext.ServiceController,
            runContext.Terminal,
            runContext.AppConfig) {
            Width  = 120,
            Height = 40
        };

        ctrl.Load();
        ctrl.Resize();

        RaiseSnapshotUpdated(runContext.ServiceController, new SystemSnapshot {
            Processes = new ProcessInfo {
                Metrics = new ProcessMetrics {
                    Entries = [
                        new ProcessEntry {
                            Pid             = 4242,
                            ProcessName     = "proc4242",
                            FileDescription = "Distinctive Test Process",
                            CpuTimePercent  = 0.5,
                        },
                    ],
                },
            },
        });

        ctrl.Draw();

        Assert.Contains("Distinctive Test Process", CapturedOutput());

        ctrl.Unload();
    }

    private static void RaiseSnapshotUpdated(ServiceController serviceController, SystemSnapshot snapshot)
    {
        FieldInfo? field = typeof(ServiceController).GetField(
            "SystemSnapshotUpdated", BindingFlags.NonPublic | BindingFlags.Instance);

        MulticastDelegate? handler = (MulticastDelegate?)field!.GetValue(serviceController);
        handler?.DynamicInvoke(serviceController, new SystemSnapshotEventArgs(snapshot));
    }

    [Fact]
    public void Redraws_And_Pane_Navigation_Add_No_Chart_Samples()
    {
        runContext.AppConfig.DefaultLayout = null;

        ForwardingTerminal terminal = new(runContext.Terminal);
        Screen screen               = new(terminal) { Width = 120, Height = 40 };

        SummaryControl2 ctrl = new(runContext.ServiceController, terminal, runContext.AppConfig) {
            Width  = 120,
            Height = 40
        };

        screen.Controls.Add(ctrl);
        ctrl.Load();
        ctrl.Resize();
        ctrl.SetFocus();

        RaiseSnapshotUpdated(runContext.ServiceController, CpuSnapshot());
        Assert.Equal(1, ChartSampleCount(ctrl));

        for (int i = 0; i < 5; i++) {
            ctrl.Draw();
        }

        bool handled = false;

        ctrl.KeyPressed(new ConsoleKeyInfo(
            '\0',
            ConsoleKey.RightArrow,
            false,
            false,
            false), ref handled);

        ctrl.KeyPressed(new ConsoleKeyInfo(
            '\0',
            ConsoleKey.LeftArrow,
            false,
            false,
            false), ref handled);

        Assert.Equal(1, ChartSampleCount(ctrl));

        ctrl.Unload();
    }

    [Fact]
    public void Reloading_Shows_The_Last_Snapshot_In_The_Metres()
    {
        SummaryControl2 ctrl = new(
            runContext.ServiceController,
            runContext.Terminal,
            runContext.AppConfig,
            new LayoutTree<SummaryPane>(new SummaryPane(PaneControlType.CpuMetre))) {
            Width  = 60,
            Height = 30
        };

        ctrl.Load();
        ctrl.Resize();

        RaiseSnapshotUpdated(runContext.ServiceController, new SystemSnapshot {
            Cpu = new CpuInfo {
                Metrics = new CpuMetrics {
                    CpuPercentKernelTime = 0.1,
                    CpuPercentUserTime   = 0.2,
                }
            }
        });

        ctrl.Unload();
        ctrl.Load();

        Assert.StartsWith("CPU% 30", ctrl.Controls.OfType<MetreControl>().Single().Text);

        ctrl.Unload();
    }

    [Fact]
    public void Right_Arrow_Cycles_Through_Every_Pane_In_Tree_Order_And_Then_Stops()
    {
        // Only Left/Right should cycle between panes. Up/Down go to the focused pane's own 
        // handling (e.g. a Process pane's list scrolling) and must never move focus to
        // another pane, and Right must reach every pane - including stepping down out of the chart
        // row into the Process pane underneath it, which a spatial (rather than tree-order) search
        // previously failed to do.

        // The pane count below is the fallback layout's (Cpu, Memory, Gpu, Process) - clear
        // the configured default so that's the tree loaded, not the shipped default layout.
        runContext.AppConfig.DefaultLayout = null;

        ForwardingTerminal terminal = new(runContext.Terminal);
        Screen screen               = new(terminal) { Width = 120, Height = 40 };

        SummaryControl2 ctrl = new(runContext.ServiceController, terminal, runContext.AppConfig) {
            Width  = 120,
            Height = 40
        };

        screen.Controls.Add(ctrl);
        ctrl.Load();
        ctrl.Resize();
        ctrl.SetFocus();

        ConsoleKeyInfo right = new(
            '\0',
            ConsoleKey.RightArrow,
            false,
            false,
            false);

        bool handled;

        // Cpu -> Memory -> Gpu -> Process: three Right presses reach the Process pane, the fourth
        // has nowhere further to go and must be left unhandled rather than looping or getting stuck.
        for (int i = 0; i < 3; i++) {
            handled = false;
            ctrl.KeyPressed(right, ref handled);
            Assert.True(handled);
        }

        handled = false;
        ctrl.KeyPressed(right, ref handled);
        Assert.False(handled);

        ctrl.Unload();
    }

    [Fact]
    public void Right_Onto_A_Disk_Stack_Pane_Then_Down_Moves_Its_Selection()
    {
        // Six disks in a DiskStack pane that shows three rows: once Right reaches the pane, Down moves
        // the selection in its list, and Left still moves focus back.
        
        LayoutTree<SummaryPane> tree = new(new SummaryPane(PaneControlType.Cpu));
        tree.Split(tree.RootId, Orientation.Row, new SummaryPane(PaneControlType.DiskStack));

        ForwardingTerminal terminal = new(runContext.Terminal);
        Screen screen               = new(terminal) { Width = 160, Height = 6 };

        SummaryControl2 ctrl = new(
            runContext.ServiceController,
            terminal,
            runContext.AppConfig,
            tree) {
            Width  = 160,
            Height = 6
        };

        screen.Controls.Add(ctrl);
        ctrl.Load();
        ctrl.Resize();
        ctrl.SetFocus();

        DiskStackControl stack = Assert.Single(ctrl.PaneControls.Values.OfType<DiskStackControl>());

        stack.Sample(new SystemSnapshot {
            Disk = new DiskInfo {
                Specs = new DiskSpecs {
                    Devices = [.. Enumerable.Range(0, 6).Select(i => new DiskDevice { Index = i })]
                }
            }
        });

        bool Press(ConsoleKey key)
        {
            bool handled = false;

            ctrl.KeyPressed(new ConsoleKeyInfo(
                '\0',
                key,
                false,
                false,
                false), ref handled);

            return handled;
        }

        Assert.True(Press(ConsoleKey.RightArrow));
        Assert.Same(stack, GetFocusedPane(ctrl));

        Assert.True(Press(ConsoleKey.DownArrow));
        Assert.Equal(1, stack.DiskView.SelectedIndex);

        Assert.True(Press(ConsoleKey.LeftArrow));
        Assert.IsType<Chart>(GetFocusedPane(ctrl));

        ctrl.Unload();
    }

    [Fact]
    public void Right_Onto_A_Gpu_Stack_Pane_Then_Down_Moves_Its_Selection()
    {
        // Six GPUs in a GpuStack pane that shows three rows: once Right reaches the pane, Down moves the
        // selection in its list, and Left still moves focus back.
        
        LayoutTree<SummaryPane> tree = new(new SummaryPane(PaneControlType.Cpu));
        tree.Split(tree.RootId, Orientation.Row, new SummaryPane(PaneControlType.GpuStack));

        ForwardingTerminal terminal = new(runContext.Terminal);
        Screen screen               = new(terminal) { Width = 160, Height = 6 };

        SummaryControl2 ctrl = new(
            runContext.ServiceController,
            terminal,
            runContext.AppConfig,
            tree) {
            Width  = 160,
            Height = 6
        };

        screen.Controls.Add(ctrl);
        ctrl.Load();
        ctrl.Resize();
        ctrl.SetFocus();

        GpuStackControl stack = Assert.Single(ctrl.PaneControls.Values.OfType<GpuStackControl>());

        stack.Sample(new SystemSnapshot {
            Gpu = new GpuInfo {
                Specs = new GpuSpecs {
                    Devices = [.. Enumerable.Range(0, 6).Select(i => new GpuDevice { Index = i, AdapterLuid = 100 + i })]
                }
            }
        });

        bool Press(ConsoleKey key)
        {
            bool handled = false;

            ctrl.KeyPressed(new ConsoleKeyInfo(
                '\0',
                key,
                false,
                false,
                false), ref handled);

            return handled;
        }

        Assert.True(Press(ConsoleKey.RightArrow));
        Assert.Same(stack, GetFocusedPane(ctrl));

        Assert.True(Press(ConsoleKey.DownArrow));
        Assert.Equal(1, stack.GpuView.SelectedIndex);

        Assert.True(Press(ConsoleKey.LeftArrow));
        Assert.IsType<Chart>(GetFocusedPane(ctrl));

        ctrl.Unload();
    }

    [Fact]
    public void Right_Onto_A_Network_Stack_Pane_Then_Down_Moves_Its_Selection()
    {
        // Six adapters in a NetworkStack pane that shows three rows: once Right reaches the pane, Down
        // moves the selection in its list, and Left still moves focus back.
        
        LayoutTree<SummaryPane> tree = new(new SummaryPane(PaneControlType.Cpu));
        tree.Split(tree.RootId, Orientation.Row, new SummaryPane(PaneControlType.NetworkStack));

        ForwardingTerminal terminal = new(runContext.Terminal);
        Screen screen               = new(terminal) { Width = 160, Height = 6 };

        SummaryControl2 ctrl = new(
            runContext.ServiceController,
            terminal,
            runContext.AppConfig,
            tree) {
            Width  = 160,
            Height = 6
        };

        screen.Controls.Add(ctrl);
        ctrl.Load();
        ctrl.Resize();
        ctrl.SetFocus();

        NetworkStackControl stack = Assert.Single(ctrl.PaneControls.Values.OfType<NetworkStackControl>());

        stack.Sample(new SystemSnapshot {
            Network = new NetworkInfo {
                Metrics = new NetworkMetrics {
                    Devices = [.. Enumerable.Range(0, 6).Select(i => new NetworkDeviceMetrics { InterfaceIndex = (uint)i, InterfaceLuid = (ulong)i })]
                }
            }
        });

        bool Press(ConsoleKey key)
        {
            bool handled = false;

            ctrl.KeyPressed(new ConsoleKeyInfo(
                '\0',
                key,
                false,
                false,
                false), ref handled);

            return handled;
        }

        Assert.True(Press(ConsoleKey.RightArrow));
        Assert.Same(stack, GetFocusedPane(ctrl));

        Assert.True(Press(ConsoleKey.DownArrow));
        Assert.Equal(1, stack.NetworkView.SelectedIndex);

        Assert.True(Press(ConsoleKey.LeftArrow));
        Assert.IsType<Chart>(GetFocusedPane(ctrl));

        ctrl.Unload();
    }

    [Fact]
    public void Right_Onto_A_Power_Pane_Then_Down_Moves_Its_Selection()
    {
        // Ten readings in a Power pane that shows five rows: once Right reaches the pane, Down moves the
        // selection in its list, and Left still moves focus back.
        
        LayoutTree<SummaryPane> tree = new(new SummaryPane(PaneControlType.Cpu));
        tree.Split(tree.RootId, Orientation.Row, new SummaryPane(PaneControlType.Power));

        ForwardingTerminal terminal = new(runContext.Terminal);
        Screen screen               = new(terminal) { Width = 120, Height = 8 };

        SummaryControl2 ctrl = new(
            runContext.ServiceController,
            terminal,
            runContext.AppConfig,
            tree) {
            Width  = 120,
            Height = 8
        };

        screen.Controls.Add(ctrl);
        ctrl.Load();
        ctrl.Resize();
        ctrl.SetFocus();

        PowerControl power = Assert.Single(ctrl.PaneControls.Values.OfType<PowerControl>());

        power.Sample(new SystemSnapshot {
            Power = new PowerInfo {
                Metrics = new PowerMetrics {
                    Readings = [.. Enumerable.Range(0, 10).Select(i => new PowerReading {
                        Component = PowerComponent.Disk, ComponentId = $"{i}", Rail = PowerRails.Drive, Watts = i
                    })]
                }
            }
        });

        bool Press(ConsoleKey key)
        {
            bool handled = false;

            ctrl.KeyPressed(new ConsoleKeyInfo(
                '\0',
                key,
                false,
                false,
                false), ref handled);

            return handled;
        }

        Assert.True(Press(ConsoleKey.RightArrow));
        Assert.Same(power, GetFocusedPane(ctrl));

        Assert.True(Press(ConsoleKey.DownArrow));
        Assert.Equal(1, power.PowerView.SelectedIndex);

        Assert.True(Press(ConsoleKey.LeftArrow));
        Assert.IsType<Chart>(GetFocusedPane(ctrl));

        ctrl.Unload();
    }

    [Fact]
    public void Showing_A_Tree_Without_The_Focused_Pane_Focuses_Its_First_Pane()
    {
        LayoutTree<SummaryPane> twoPanes = new(new SummaryPane(PaneControlType.Cpu));
        twoPanes.Split(twoPanes.RootId, Orientation.Row, new SummaryPane(PaneControlType.Memory));

        ForwardingTerminal terminal = new(runContext.Terminal);
        Screen screen               = new(terminal) { Width = 120, Height = 40 };

        SummaryControl2 ctrl = new(
            runContext.ServiceController,
            terminal,
            runContext.AppConfig,
            twoPanes) {
            Width  = 120,
            Height = 40
        };

        screen.Controls.Add(ctrl);
        ctrl.Load();
        ctrl.Resize();
        ctrl.SetFocus();

        bool handled = false;

        ctrl.KeyPressed(new ConsoleKeyInfo(
            '\0',
            ConsoleKey.RightArrow,
            false,
            false,
            false), ref handled);

        Assert.True(handled);

        ctrl.Show(new LayoutTree<SummaryPane>(new SummaryPane(PaneControlType.Gpu)));
        ctrl.Resize();
        ctrl.SetFocus();

        Assert.Same(ctrl.PaneControls[0], GetFocusedPane(ctrl));

        ctrl.Unload();
    }

    [Fact]
    public void Sorting_A_Process_Pane_Leaves_The_Processes_View_Sort_Alone()
    {
        // A sort chosen on SUMMARY lasts for the session only. The PROCESSES view's sort, which Setup
        // saves to taskmon.ini, stays as it was, and the pane's header follows the pane's own sort.
        
        LayoutTree<SummaryPane> tree = new(new SummaryPane(PaneControlType.Process));

        ForwardingTerminal terminal = new(runContext.Terminal);
        Screen screen               = new(terminal) { Width = 120, Height = 40 };

        SummaryControl2 ctrl = new(
            runContext.ServiceController,
            terminal,
            runContext.AppConfig,
            tree) {
            Width  = 120,
            Height = 40
        };

        screen.Controls.Add(ctrl);
        ctrl.Load();
        ctrl.Resize();
        ctrl.SetFocus();

        bool handled = false;

        ctrl.KeyPressed(new ConsoleKeyInfo(
            'm',
            ConsoleKey.M,
            false,
            false,
            false), ref handled);

        handled = false;

        ctrl.KeyPressed(new ConsoleKeyInfo(
            'a',
            ConsoleKey.A,
            false,
            false,
            false), ref handled);

        ctrl.Draw();

        ProcessControl processes = Assert.IsType<ProcessControl>(ctrl.PaneControls.Values.Single());

        Assert.Equal(Statistics.Mem, processes.SortColumn);
        Assert.True(processes.SortAscending);
        Assert.StartsWith("Top MEM", processes.HeaderText);

        Assert.Equal(Statistics.Cpu, runContext.AppConfig.SortColumn);
        Assert.False(runContext.AppConfig.SortAscending);

        ctrl.Unload();
    }

    [Fact]
    public void Up_And_Down_Arrows_Never_Move_Focus_Between_Panes()
    {
        SummaryControl2 ctrl = FocusedSummary(TestLayouts.Example());

        // Move onto the Process pane, which does have its own internal use for Down (scrolling),
        // so it is the best case for confirming Down never bubbles into pane-switching.
        bool handled         = false;

        ConsoleKeyInfo right = new(
            '\0',
            ConsoleKey.RightArrow,
            false,
            false,
            false);

        ctrl.KeyPressed(right, ref handled);
        ctrl.KeyPressed(right, ref handled);
        ctrl.KeyPressed(right, ref handled);

        Control? focusedPaneBefore = GetFocusedPane(ctrl);
        Assert.IsType<ProcessControl>(focusedPaneBefore);

        handled = false;

        ctrl.KeyPressed(new ConsoleKeyInfo(
            '\0',
            ConsoleKey.DownArrow,
            false,
            false,
            false), ref handled);

        Assert.Same(focusedPaneBefore, GetFocusedPane(ctrl));

        handled = false;

        ctrl.KeyPressed(new ConsoleKeyInfo(
            '\0',
            ConsoleKey.UpArrow,
            false,
            false,
            false), ref handled);

        Assert.Same(focusedPaneBefore, GetFocusedPane(ctrl));

        ctrl.Unload();
    }
}
