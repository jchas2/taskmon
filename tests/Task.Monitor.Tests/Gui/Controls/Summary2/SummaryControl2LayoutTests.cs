using System.Drawing;
using Task.Monitor.Gui.Controls.Health;
using Task.Monitor.Gui.Controls.Summary2;
using Task.Monitor.Gui.Controls.Summary2.Layout;
using Task.Monitor.System.Controls;
using Task.Monitor.System.Controls.Metre;
using Task.Monitor.Tests.Common;

namespace Task.Monitor.Tests.Gui.Controls.Summary2;

public sealed class SummaryControl2LayoutTests
{
    private const int MetreHeight = 3;

    private readonly RunContextHelper runContextHelper;
    private readonly RunContext       runContext;

    public SummaryControl2LayoutTests()
    {
        runContextHelper = new RunContextHelper();
        runContext       = runContextHelper.GetRunContext();
    }

    private static void AssertBounds(
        SummaryControl2         summary,
        LayoutTree<SummaryPane> tree,
        PaneControlType         controlType,
        int                     x,
        int                     y,
        int                     width,
        int                     height)
    {
        int paneId       = tree.Panes().Single(p => p.Pane.ControlType == controlType).Id;
        Rectangle bounds = summary.PaneBounds[paneId];

        Assert.Equal(new Rectangle(
            x,
            y,
            width,
            height), bounds);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(45)]
    [InlineData(60)]
    public void A_Chain_Of_Metres_Stacks_Without_Gaps_Above_The_Process_Pane(int height)
    {
        // CpuCores over GpuMemory over Swap over Disk over Process, as in a hand-built htop-style layout.
        LayoutTree<SummaryPane> tree = LayoutTree<SummaryPane>.FromNodes([
            Split(
                0,
                Orientation.Column,
                0.2f,
                1,
                2), Pane(1),
            Split(
                2,
                Orientation.Column,
                0.1f,
                3,
                4), Pane(3),
            Split(
                4,
                Orientation.Column,
                0.1f,
                5,
                6), Pane(5),
            Split(
                6,
                Orientation.Column,
                0.25f,
                7,
                8), Pane(7), Pane(8),
        ], rootId: 0);

        Dictionary<int, Rectangle> bounds = LayoutWithFixed(tree, [3, 5, 7], height);

        int coresHeight = (int)(height * 0.2f);

        Assert.Equal(coresHeight, bounds[1].Height);

        Assert.Equal(new Rectangle(
            0,
            coresHeight,
            120,
            MetreHeight), bounds[3]);

        Assert.Equal(new Rectangle(
            0,
            coresHeight + MetreHeight,
            120,
            MetreHeight), bounds[5]);

        Assert.Equal(new Rectangle(
            0,
            coresHeight + MetreHeight * 2,
            120,
            MetreHeight), bounds[7]);

        Assert.Equal(new Rectangle(
            0,
            coresHeight + MetreHeight * 3,
            120,
            height - coresHeight - MetreHeight * 3), bounds[8]);
    }

    [Fact]
    public void A_Fixed_Pane_Below_A_Ratio_Pane_Takes_Exactly_Its_Rows_At_The_Bottom()
    {
        LayoutTree<SummaryPane> tree      = LayoutTree<SummaryPane>.FromNodes([Split(
            0,
            Orientation.Column,
            0.5f,
            1,
            2), Pane(1), Pane(2)], rootId: 0);

        Dictionary<int, Rectangle> bounds = LayoutWithFixed(tree, [2], height: 40);

        Assert.Equal(new Rectangle(
            0,
            0,
            120,
            37), bounds[1]);

        Assert.Equal(new Rectangle(
            0,
            37,
            120,
            3),  bounds[2]);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(50)]
    [InlineData(60)]
    public void A_Fixed_Pane_On_Top_Takes_Exactly_Its_Rows_Whatever_The_Ratio(int height)
    {
        LayoutTree<SummaryPane> tree      = LayoutTree<SummaryPane>.FromNodes([Split(
            0,
            Orientation.Column,
            0.1f,
            1,
            2), Pane(1), Pane(2)], rootId: 0);

        Dictionary<int, Rectangle> bounds = LayoutWithFixed(tree, [1], height);

        Assert.Equal(new Rectangle(
            0,
            0,
            120,
            MetreHeight),          bounds[1]);

        Assert.Equal(new Rectangle(
            0,
            MetreHeight,
            120,
            height - MetreHeight), bounds[2]);
    }

    [Theory]
    [InlineData(0.2f)]
    [InlineData(0.5f)]
    [InlineData(0.8f)]
    public void A_Health_Pane_On_Top_Takes_Exactly_Its_Resources_Rows_Whatever_The_Ratio(float ratio)
    {
        LayoutTree<SummaryPane> tree = LayoutTree<SummaryPane>.FromNodes([Split(
            0,
            Orientation.Column,
            ratio,
            1,
            2), Pane(1), Pane(2)], rootId: 0);

        tree.Nodes[1].Pane = new SummaryPane(PaneControlType.Health);
        SummaryControl2 summary = Laid(tree, []);
        int             rows    = HealthControl.ResourcesViewHeight;

        Assert.Equal(new Rectangle(
            0,
            0,
            120,
            rows),      summary.PaneBounds[1]);

        Assert.Equal(new Rectangle(
            0,
            rows,
            120,
            40 - rows), summary.PaneBounds[2]);

        Assert.Equal(rows, summary.PaneControls[1].Height);
    }

    [Fact]
    public void A_Health_Pane_Without_Room_For_Its_Resources_Rows_Is_Hidden()
    {
        LayoutTree<SummaryPane> tree = new(new SummaryPane(PaneControlType.Health));

        SummaryControl2 summary = Laid(tree, [], height: HealthControl.ResourcesViewHeight - 1);

        Assert.IsType<HealthControl>(summary.PaneControls[tree.RootId]);
        Assert.False(summary.PaneControls[tree.RootId].Visible);
    }

    [Fact]
    public void A_Metre_Given_More_Rows_Keeps_Its_Own_Height()
    {
        // Beside a taller pane a metre keeps its own height; the summary blanks the rest of its pane.
        LayoutTree<SummaryPane> tree = LayoutTree<SummaryPane>.FromNodes([Split(
            0,
            Orientation.Row,
            0.5f,
            1,
            2), Pane(1), Pane(2)], rootId: 0);

        SummaryControl2 summary = Laid(tree, [1]);
        Control         metre   = summary.PaneControls[1];

        Assert.Equal(40, summary.PaneBounds[1].Height);
        Assert.Equal(MetreHeight, metre.Height);
        Assert.True(metre.Visible);
    }

    [Fact]
    public void A_Metre_Without_Room_For_Its_Rows_Is_Hidden()
    {
        LayoutTree<SummaryPane> tree    = new(SummaryPane.Empty);
        SummaryControl2         summary = Laid(tree, [tree.RootId], height: MetreHeight - 1);

        Assert.IsType<MetreControl>(summary.PaneControls[tree.RootId]);
        Assert.False(summary.PaneControls[tree.RootId].Visible);
    }

    [Fact]
    public void Clamps_Fixed_Panes_When_There_Is_Not_Enough_Room()
    {
        LayoutTree<SummaryPane> tree = LayoutTree<SummaryPane>.FromNodes([
            Split(
                0,
                Orientation.Column,
                0.5f,
                1,
                2), Split(
                    1,
                    Orientation.Column,
                    0.5f,
                    3,
                    4), Pane(2), Pane(3), Pane(4),
        ], rootId: 0);

        Dictionary<int, Rectangle> bounds = LayoutWithFixed(tree, [3, 4], height: 4);

        Assert.All(bounds.Values, rect => Assert.True(rect.Height >= 0));
        Assert.Equal(4, bounds[2].Height + bounds[3].Height + bounds[4].Height);
        Assert.Equal(MetreHeight, bounds[3].Height);
    }

    [Fact]
    public void Computes_Expected_Rects_For_The_Example_Tree()
    {
        LayoutTree<SummaryPane> tree = TestLayouts.Example();

        SummaryControl2 summary = Laid(tree, []);

        // Root Column split, ratio 0.6: top row gets 24 rows, Process gets the remaining 16.
        // Top row split (ratio 1/3): Cpu gets 40 cols, the Memory|Gpu row gets the remaining 80.
        // Memory|Gpu split 50/50 within that 80: 40 cols each.
        AssertBounds(
            summary,
            tree,
            PaneControlType.Cpu,
            0,
            0,
            40,
            24);

        AssertBounds(
            summary,
            tree,
            PaneControlType.Memory,
            40,
            0,
            40,
            24);

        AssertBounds(
            summary,
            tree,
            PaneControlType.Gpu,
            80,
            0,
            40,
            24);

        AssertBounds(
            summary,
            tree,
            PaneControlType.Process,
            0,
            24,
            120,
            16);
    }

    [Fact]
    public void FindResizableSplit_Gives_A_Stacked_Metre_The_Side_By_Side_Split_Above_It()
    {
        // Row(Pane, Column(Metre, Process)): the metre's height is fixed but its width is not.
        LayoutTree<SummaryPane> tree = LayoutTree<SummaryPane>.FromNodes([
            Split(
                0,
                Orientation.Row,
                0.5f,
                1,
                2), Pane(1),
            Split(
                2,
                Orientation.Column,
                0.5f,
                3,
                4), Pane(3), Pane(4),
        ], rootId: 0);

        SummaryControl2 summary      = Laid(tree, [3]);

        Assert.Equal((0, false), summary.FindResizableSplit(3));
        Assert.Equal((0, false), summary.FindResizableSplit(4));
    }

    [Fact]
    public void FindResizableSplit_Moves_The_Split_Above_A_Pane_Sitting_On_A_Metre_Row()
    {
        // Pane over (Memory over a row of metres), as in Dashboard.
        LayoutTree<SummaryPane> tree = LayoutTree<SummaryPane>.FromNodes([
            Split(
                0,
                Orientation.Column,
                0.5f,
                1,
                2), Pane(1),
            Split(
                2,
                Orientation.Column,
                0.5f,
                3,
                4), Pane(3),
            Split(
                4,
                Orientation.Row,
                0.5f,
                5,
                6), Pane(5), Pane(6),
        ], rootId: 0);

        SummaryControl2 summary      = Laid(tree, [5, 6]);

        Assert.Equal((0, false), summary.FindResizableSplit(3));
        Assert.Equal((4, true),  summary.FindResizableSplit(5));
    }

    [Fact]
    public void FindResizableSplit_Skips_The_Metre_Splits_Above_A_Pane()
    {
        // CpuCores over a metre chain over Process, as in HTop Modern.
        LayoutTree<SummaryPane> tree = LayoutTree<SummaryPane>.FromNodes([
            Split(
                0,
                Orientation.Column,
                0.2f,
                1,
                2), Pane(1),
            Split(
                2,
                Orientation.Column,
                0.1f,
                3,
                4), Pane(3),
            Split(
                4,
                Orientation.Column,
                0.25f,
                5,
                6), Pane(5), Pane(6),
        ], rootId: 0);

        SummaryControl2 summary      = Laid(tree, [3, 5]);

        Assert.Equal((0, false), summary.FindResizableSplit(6));
        Assert.Equal((0, true),  summary.FindResizableSplit(1));
        Assert.Null(summary.FindResizableSplit(3));
    }

    [Fact]
    public void FindResizableSplit_Uses_The_Parent_Of_A_Plain_Split()
    {
        LayoutTree<SummaryPane> tree = LayoutTree<SummaryPane>.FromNodes([Split(
            0,
            Orientation.Column,
            0.5f,
            1,
            2), Pane(1), Pane(2)], rootId: 0);

        SummaryControl2 summary      = Laid(tree, []);

        Assert.Equal((0, true),  summary.FindResizableSplit(1));
        Assert.Equal((0, false), summary.FindResizableSplit(2));
    }

    private SummaryControl2 Laid(LayoutTree<SummaryPane> tree, int[] metreIds, int height = 40)
    {
        foreach (int id in metreIds) {
            tree.Nodes[id].Pane = new SummaryPane(PaneControlType.GpuMetre);
        }

        SummaryControl2 summary = new(
            runContext.ServiceController,
            runContext.Terminal,
            runContext.AppConfig,
            tree) {
            Width  = 120,
            Height = height
        };

        summary.Resize();

        return summary;
    }

    private Dictionary<int, Rectangle> LayoutWithFixed(LayoutTree<SummaryPane> tree, int[] metreIds, int height) =>
        Laid(tree, metreIds, height).PaneBounds.ToDictionary();

    private static LayoutNode<SummaryPane> Pane(int id) => new() { Id = id, Pane = SummaryPane.Empty };

    [Fact]
    public void Sets_The_Pane_Controls_Own_Bounds_To_Match()
    {
        LayoutTree<SummaryPane> tree = TestLayouts.Example();
        SummaryControl2 summary      = Laid(tree, []);

        int cpuPaneId      = tree.Panes().Single(p => p.Pane.ControlType == PaneControlType.Cpu).Id;
        Control cpuControl = summary.PaneControls[cpuPaneId];

        Assert.Equal(0, cpuControl.X);
        Assert.Equal(0, cpuControl.Y);
        Assert.Equal(40, cpuControl.Width);
        Assert.Equal(24, cpuControl.Height);
    }

    [Fact]
    public void Side_By_Side_Metres_Stack_As_One_Metre_High()
    {
        LayoutTree<SummaryPane> tree = LayoutTree<SummaryPane>.FromNodes([
            Split(
                0,
                Orientation.Column,
                0.5f,
                1,
                2), Split(
                    1,
                    Orientation.Row,
                    0.5f,
                    3,
                    4), Pane(2), Pane(3), Pane(4),
        ], rootId: 0);

        Dictionary<int, Rectangle> bounds = LayoutWithFixed(tree, [3, 4], height: 40);

        Assert.Equal(new Rectangle(
            0,
            0,
            60,
            MetreHeight),      bounds[3]);

        Assert.Equal(new Rectangle(
            60,
            0,
            60,
            MetreHeight),      bounds[4]);

        Assert.Equal(new Rectangle(
            0,
            MetreHeight,
            120,
            40 - MetreHeight), bounds[2]);
    }

    private static LayoutNode<SummaryPane> Split(
        int         id,
        Orientation orientation,
        float       ratio,
        int         firstId,
        int         secondId) =>
        new() { Id = id, IsSplit = true, Orientation = orientation, Ratio = ratio, FirstId = firstId, SecondId = secondId };

    [Fact]
    public void Two_Stacked_Metres_Take_Their_Combined_Rows()
    {
        LayoutTree<SummaryPane> tree = LayoutTree<SummaryPane>.FromNodes([
            Split(
                0,
                Orientation.Column,
                0.5f,
                1,
                2), Split(
                    1,
                    Orientation.Column,
                    0.5f,
                    3,
                    4), Pane(2), Pane(3), Pane(4),
        ], rootId: 0);

        Dictionary<int, Rectangle> bounds = LayoutWithFixed(tree, [3, 4], height: 40);

        Assert.Equal(new Rectangle(
            0,
            0,
            120,
            MetreHeight),          bounds[3]);

        Assert.Equal(new Rectangle(
            0,
            MetreHeight,
            120,
            MetreHeight),          bounds[4]);

        Assert.Equal(new Rectangle(
            0,
            MetreHeight * 2,
            120,
            40 - MetreHeight * 2), bounds[2]);
    }
}
