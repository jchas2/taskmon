using Task.Monitor.System.Controls;
using Task.Monitor.System.Controls.ListView;

namespace Task.Monitor.Tests.Gui.Controls;

internal static class ListPaneTestHelper
{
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
