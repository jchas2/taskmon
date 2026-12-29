using System.Drawing;
using System.Reflection;
using Task.Monitor.Cli.Utils;
using Task.Monitor.Configuration;
using Task.Monitor.Gui.Controls.Performance;
using Task.Monitor.System;
using Task.Monitor.System.Controls;
using Task.Monitor.System.Services;
using Task.Monitor.System.Services.Cpu;
using Task.Monitor.System.Services.Disk;
using Task.Monitor.System.Services.Memory;
using Task.Monitor.System.Services.Npu;
using Task.Monitor.System.Services.Power;
using Task.Monitor.System.Tests.Controls;
using Task.Monitor.Tests.Common;

namespace Task.Monitor.Tests.Gui.Controls.Performance;

public sealed class PerformanceControlTests
{
    private static readonly Color highlightColour = ColorTranslator.FromHtml("#3b5070");
    private static readonly Color stripColour     = ColorTranslator.FromHtml("#1a1b26");
    private static readonly Color textColour      = ColorTranslator.FromHtml("#9ece6a");
    private static readonly Color panelColour     = ColorTranslator.FromHtml("#0f1610");

    private const int BottomLine  = 4;
    private const int EmptyRow    = 2;
    private const int EntryHeight = 7;
    private const int TextWidth   = 42 - 14;
    private const int TitleRow    = 1;
    private const int TopLine     = 3;

    private readonly RunContextHelper runContextHelper;
    private readonly RunContext       runContext;

    public PerformanceControlTests()
    {
        runContextHelper = new RunContextHelper();
        runContext       = runContextHelper.GetRunContext();
    }

    [Fact]
    public void A_Selected_Entry_That_Goes_Passes_The_Selection_To_One_Of_Its_Kind()
    {
        // The all-disks entry gives way to one per disk, and the selection moves to the first of them.
        PerformanceControl ctrl = Create();

        Press(ctrl, ConsoleKey.DownArrow, times: 3);
        RaiseSnapshotUpdated(SnapshotWithDisks(4, 5));

        Assert.Equal(4, Assert.IsType<DiskPerformanceControl>(ctrl.Selected).DiskIndex);

        ctrl.Unload();
    }

    private string CapturedOutput() =>
        string.Concat(runContextHelper.terminal.Invocations
            .Where(invocation => invocation.Method.Name == "Write"
                && invocation.Arguments.Count == 1
                && invocation.Arguments[0] is string)
            .Select(invocation => (string)invocation.Arguments[0]!));

    private PerformanceControl Create(int width = 160, int height = 50, ISystemTerminal? terminal = null)
    {
        PerformanceControl ctrl = new(runContext.ServiceController, terminal ?? new ForwardingTerminal(runContext.Terminal), runContext.AppConfig) {
            Width  = width,
            Height = height
        };

        ctrl.Load();
        ctrl.Resize();

        return ctrl;
    }

    private string DrawColumn(
        Color           panelBg,
        Color           stripBg,
        int             width    = 140,
        SystemSnapshot? snapshot = null)
    {
        RecordingTerminal terminal = new();
        Theme             theme    = runContext.AppConfig.Theme;

        theme.BackgroundHighlightInactive        = highlightColour;
        theme.ForegroundHighlightInactive        = textColour;
        theme.PerformancePanelBackground         = panelBg;
        theme.PerformancePanelForeground         = textColour;
        theme.PerformancePanelTitlebarBackground = stripBg;
        theme.PerformancePanelTitlebarForeground = textColour;

        // Two entries: the CPU's, selected (without focus), over the memory's.
        PerformanceControl ctrl = Create(width, height: 2 * EntryHeight, terminal);

        if (snapshot is not null) {
            RaiseSnapshotUpdated(snapshot);
        }

        terminal.Reset();
        ctrl.Draw();
        ctrl.Unload();

        return terminal.Output;
    }

    [Fact]
    public void Draws_An_Npu_Entry_Titled_Like_The_Gpu()
    {
        PerformanceControl ctrl = Create();
        RaiseSnapshotUpdated(SnapshotWithNpu());
        string output = CapturedOutput();

        Assert.Contains("NPU 0  Apple Neural Engine", output);
        Assert.Contains("16 cores", output);
        Assert.Contains("(1.3 W)", output);

        ctrl.Unload();
    }

    [Fact]
    public void Each_Disk_Gets_An_Entry_That_Lasts_While_The_Disk_Does()
    {
        PerformanceControl ctrl = Create();
        RaiseSnapshotUpdated(SnapshotWithDisks(0, 1));
        List<DiskPerformanceControl> first = [.. ctrl.Details.OfType<DiskPerformanceControl>()];
        RaiseSnapshotUpdated(SnapshotWithDisks(0, 1));
        List<DiskPerformanceControl> second = [.. ctrl.Details.OfType<DiskPerformanceControl>()];

        Assert.Equal([0, 1], first.Select(disk => disk.DiskIndex));
        Assert.Equal(first, second);

        ctrl.Unload();
    }

    [Fact]
    public void Each_Npu_Comes_After_The_Gpu()
    {
        PerformanceControl ctrl = Create();
        RaiseSnapshotUpdated(SnapshotWithNpu());

        Assert.Equal(
            [typeof(CpuPerformanceControl), 
             typeof(MemoryPerformanceControl), 
             typeof(GpuPerformanceControl), 
             typeof(NpuPerformanceControl), 
             typeof(DiskPerformanceControl), 
             typeof(NetworkPerformanceControl)],
            Kinds(ctrl));

        ctrl.Unload();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Entry_Charts_Follow_ShowSmallMetreGrid_On_Every_Load(bool showGrid)
    {
        runContext.AppConfig.ShowSmallMetreGrid = !showGrid;
        runContext.AppConfig.ShowLargeMetreGrid = !showGrid;

        PerformanceControl ctrl = Create(width: 120, height: 40);
        ctrl.Unload();

        runContext.AppConfig.ShowSmallMetreGrid = showGrid;
        ctrl.Load();

        Assert.All(ctrl.Details, detail => Assert.Equal(showGrid, ((IPerformanceDetail)detail).Spark.ShowGrid));

        ctrl.Unload();
    }

    private static Type[] Kinds(PerformanceControl ctrl) => [.. ctrl.Details.Select(detail => detail.GetType())];

    private static string LineAt(AnsiScreen screen, int y, int textWidth) =>
        string.Concat(Enumerable.Range(1, textWidth - 2).Select(x => screen[x, y].Glyph));

    [Theory]
    [InlineData(DrawingCapabilities.All)]
    [InlineData(DrawingCapabilities.QuadrantGlyphs)]
    [InlineData(DrawingCapabilities.SeamlessBlockGlyphs)]
    [InlineData(DrawingCapabilities.None)]
    public void Long_Text_Is_Cut_Inside_The_Margins(DrawingCapabilities capabilities)
    {
        const int NarrowWidth     = 94;
        const int NarrowTextWidth = 28 - 14;

        Control.DrawingCapabilities = capabilities;

        try {
            AnsiScreen screen = new(DrawColumn(
                panelColour,
                stripColour,
                NarrowWidth,
                SnapshotWithLongText()));

            Assert.Equal("32 logical p", LineAt(screen, BottomLine,            NarrowTextWidth));
            Assert.Equal("96.0 GB/128.", LineAt(screen, EntryHeight + TopLine, NarrowTextWidth));

            // The CPU's entry is selected and the memory's isn't. Each margin looks as it does on the empty row above.
            foreach (int entry in new[] { 0, 1 }) {
                foreach (int line in new[] { TopLine, BottomLine }) {
                    foreach (int x in new[] { 0, NarrowTextWidth - 1 }) {
                        Assert.Equal(screen[x, entry * EntryHeight + EmptyRow], screen[x, entry * EntryHeight + line]);
                    }
                }
            }
        }
        finally {
            Control.DrawingCapabilities = DrawingCapabilities.All;
        }
    }

    [Fact]
    public void Long_Text_Is_Whole_When_There_Is_Room()
    {
        AnsiScreen screen = new(DrawColumn(panelColour, stripColour, snapshot: SnapshotWithLongText()));

        Assert.Equal("32 logical processors", LineAt(screen, BottomLine,            TextWidth).TrimEnd());
        Assert.Equal("96.0 GB/128.0 GB",      LineAt(screen, EntryHeight + TopLine, TextWidth).TrimEnd());
    }

    private static void Press(PerformanceControl ctrl, ConsoleKey key, int times = 1)
    {
        for (int i = 0; i < times; i++) {
            bool handled = false;

            ctrl.KeyPressed(new ConsoleKeyInfo(
                '\0',
                key,
                false,
                false,
                false), ref handled);
        }
    }

    private void RaiseSnapshotUpdated(SystemSnapshot snapshot)
    {
        MulticastDelegate? handler = (MulticastDelegate?)typeof(ServiceController)
            .GetField("SystemSnapshotUpdated", BindingFlags.NonPublic | BindingFlags.Instance)!
            .GetValue(runContext.ServiceController);

        handler?.DynamicInvoke(runContext.ServiceController, new SystemSnapshotEventArgs(snapshot));
    }

    [Fact]
    public void Selected_Entry_Without_Quadrants_Keeps_Its_Text_Inside_A_One_Cell_Margin()
    {
        // Without corner glyphs (conhost on Windows) the selected entry's highlight is a block of whole cells one cell
        // in from each edge instead of half cells.
        Control.DrawingCapabilities = DrawingCapabilities.SeamlessBlockGlyphs;

        try {
            AnsiScreen screen = new(DrawColumn(panelColour, stripColour));

            string panel     = AnsiScreen.Key(panelColour);
            string highlight = AnsiScreen.Key(highlightColour);

            for (int y = 0; y < EntryHeight; y++) {
                for (int x = 0; x < TextWidth; x++) {
                    bool edge = x == 0 || x == TextWidth - 1 || y == 0 || y == EntryHeight - 1;

                    Assert.Equal(edge ? panel : highlight, screen[x, y].Background);

                    if (edge) {
                        Assert.Equal(' ', screen[x, y].Glyph);
                    }
                }
            }

            Assert.Equal(new CpuPerformanceControl(runContext.Terminal, runContext.AppConfig).Title[0], screen[1, TitleRow].Glyph);
        }
        finally {
            Control.DrawingCapabilities = DrawingCapabilities.All;
        }
    }

    private static SystemSnapshot SnapshotWithDisks(params int[] indexes) =>
        new() {
            Disk = new DiskInfo {
                Specs   = new DiskSpecs { Devices = [.. indexes.Select(index => new DiskDevice { Index = index })] },
                Metrics = new DiskMetrics { Devices = [.. indexes.Select(index => new DiskDeviceMetrics { Index = index })] }
            }
        };

    private static SystemSnapshot SnapshotWithLongText() =>
        new() {
            Cpu    = new CpuInfo { Specs = new CpuSpecs { CpuCores = 32, CpuFrequency = 4500 } },
            Memory = new MemoryInfo { Metrics = new MemoryMetrics { TotalPhysical = 128UL << 30, AvailablePhysical = 32UL << 30 } }
        };

    internal static SystemSnapshot SnapshotWithNpu() =>
        new() {
            Npu   = new NpuInfo {
                Specs   = new NpuSpecs { Devices = [new NpuDevice { Index = 0, Description = "Apple Neural Engine", Vendor = "Apple", Cores = 16, Architecture = "h15g", Version = "144.17" }] },
                Metrics = new NpuMetrics { Devices = [new NpuDeviceMetrics { Index = 0, ActiveRatio = 0.5 }] }
            },
            Power = new PowerInfo {
                Metrics = new PowerMetrics {
                    Readings = [new PowerReading { Component = PowerComponent.NeuralEngine, Rail = "Neural Engine", Watts = 1.3 }]
                }
            }
        };

    [Fact]
    public void Starts_With_One_Entry_Per_Kind_And_No_Npu()
    {
        // Before any snapshot there is one entry for each kind, covering all its devices; an NPU only
        // gets one when there is a device.
        PerformanceControl ctrl = Create();

        Assert.Equal(
            [typeof(CpuPerformanceControl), typeof(MemoryPerformanceControl), typeof(GpuPerformanceControl), typeof(DiskPerformanceControl), typeof(NetworkPerformanceControl)],
            Kinds(ctrl));

        ctrl.Unload();
    }

    [Fact]
    public void The_Column_Scrolls_To_Keep_The_Selection_In_View()
    {
        PerformanceControl ctrl = Create(height: 3 * EntryHeight);

        bool[] Shown() => [.. ctrl.Details.Select(detail => ((IPerformanceDetail)detail).Spark.Visible)];

        Press(ctrl, ConsoleKey.DownArrow, times: 2);
        bool[] lastInView = Shown();

        Press(ctrl, ConsoleKey.DownArrow, times: 2);
        bool[] atTheEnd = Shown();

        Press(ctrl, ConsoleKey.UpArrow, times: 3);
        bool[] backAtTheSecond = Shown();

        ctrl.Unload();

        Assert.Equal([true, true, true, false, false], lastInView);
        Assert.Equal([false, false, true, true, true], atTheEnd);
        Assert.Equal([false, true, true, true, false], backAtTheSecond);
    }

    [Theory]
    [InlineData(true,  false)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true,  true)]
    public void Unselected_Title_Edges_Are_Half_Panel_Background_And_Half_Strip(bool panelTransparent, bool stripTransparent)
    {
        Color panelBg = panelTransparent ? ConsolePalette.Transparent : panelColour;
        Color stripBg = stripTransparent ? ConsolePalette.Transparent : stripColour;

        AnsiScreen screen = new(DrawColumn(panelBg, stripBg));

        string outside = AnsiScreen.Key(panelBg);
        string inside  = AnsiScreen.Key(stripBg);

        Assert.Equal((outside, inside), screen.HalvesAt(x: 0,             y: EntryHeight + TitleRow));
        Assert.Equal((inside, outside), screen.HalvesAt(x: TextWidth - 1, y: EntryHeight + TitleRow));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Unselected_Title_Edges_Are_Whole_Strip_Cells_Without_Seamless_Glyphs(bool panelTransparent)
    {
        Color  panelBg = panelTransparent ? ConsolePalette.Transparent : panelColour;
        string inside  = AnsiScreen.Key(stripColour);

        Control.DrawingCapabilities = DrawingCapabilities.QuadrantGlyphs;

        try {
            AnsiScreen screen = new(DrawColumn(panelBg, stripColour));

            Assert.Equal((inside, inside), screen.HalvesAt(x: 0,             y: EntryHeight + TitleRow));
            Assert.Equal((inside, inside), screen.HalvesAt(x: TextWidth - 1, y: EntryHeight + TitleRow));
        }
        finally {
            Control.DrawingCapabilities = DrawingCapabilities.All;
        }
    }
}
