using Task.Monitor.Configuration;
using Task.Monitor.System.Controls;
using Task.Monitor.System.Controls.Chart;
using Task.Monitor.System.Controls.ListView;

namespace Task.Monitor.Tests.Gui.Controls;

internal static class ListPaneTestHelper
{
    public static void AssertMetreColumnsFollowTheSetting(Control ctrl, AppConfig appConfig, int[] metreColumns)
    {
        // The process pane also holds a one column sort list.
        ListViewColumnHeader[] columnHeaders = ctrl.Controls.OfType<ListView>()
            .Select(view => view.ColumnHeaders.ToArray())
            .MaxBy(headers => headers.Length)!;

        Assert.Equal(
            metreColumns,
            Enumerable.Range(0, columnHeaders.Length).Where(i => columnHeaders[i].ColumnStyle == ListViewColumnStyle.Metre));

        foreach (MetreControlStyle style in Enum.GetValues<MetreControlStyle>()) {
            // A style changed in Setup reaches the list when it loads again.
            ctrl.Unload();
            appConfig.MetreStyle = style;
            ctrl.Load();

            Assert.All(metreColumns, column => Assert.Equal(style, columnHeaders[column].MetreStyle));
        }
    }

    public static ListView Detail(Control ctrl) =>
        ctrl.Controls.OfType<ListView>().Single(view => view.HeaderText == "DETAIL");

    public static ListViewSubItem SelectedStatusCell(Control ctrl)
    {
        string status = Detail(ctrl).Items.Cast<ListViewItem>()
            .Single(row => row.SubItems[0].Text == "Status")
            .SubItems[1].Text;

        return ctrl.Controls.OfType<ListView>()
            .Where(view => view.HeaderText != "DETAIL")
            .SelectMany(view => view.Items.Cast<ListViewItem>())
            .SelectMany(row => row.SubItems.Cast<ListViewSubItem>())
            .Single(cell => cell.Text == status);
    }
}
