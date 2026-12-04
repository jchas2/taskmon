using System.Reflection;
using Task.Monitor.Configuration;
using Task.Monitor.Gui.Controls.Summary2.Layout;

namespace Task.Monitor.Tests.Gui.Controls.Summary2;

internal static class TestLayouts
{
    public static LayoutTree<SummaryPane> Example() =>
        LayoutTree<SummaryPane>.FromNodes([
            new LayoutNode<SummaryPane> { Id = 0, IsSplit = true, Orientation = Orientation.Column, Ratio = 0.6f, FirstId = 1, SecondId = 2 },
            new LayoutNode<SummaryPane> { Id = 1, IsSplit = true, Orientation = Orientation.Row, Ratio = 1f / 3f, FirstId = 3, SecondId = 4 },
            new LayoutNode<SummaryPane> { Id = 2, Pane = new(PaneControlType.Process, Statistics.Process | Statistics.Pid | Statistics.Cpu | Statistics.Mem) },
            new LayoutNode<SummaryPane> { Id = 3, Pane = new(PaneControlType.Cpu) },
            new LayoutNode<SummaryPane> { Id = 4, IsSplit = true, Orientation = Orientation.Row, Ratio = 0.5f, FirstId = 5, SecondId = 6 },
            new LayoutNode<SummaryPane> { Id = 5, Pane = new(PaneControlType.Memory) },
            new LayoutNode<SummaryPane> { Id = 6, Pane = new(PaneControlType.Gpu) },
        ], rootId: 0);

    public static void Register(AppConfig appConfig, SummaryControlLayout layout)
    {
        // AppConfig only takes a default layout it already knows about, and SaveLayout needs a
        // real config directory - so the layout is added to its list directly.

        FieldInfo? field = typeof(AppConfig).GetField(
            "allLayouts", BindingFlags.NonPublic | BindingFlags.Instance);

        ((List<SummaryControlLayout>)field!.GetValue(appConfig)!).Add(layout);
    }

    public static void Use(AppConfig appConfig, SummaryControlLayout layout)
    {
        Register(appConfig, layout);
        appConfig.DefaultLayout = layout;
    }
}
