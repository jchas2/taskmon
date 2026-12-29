#if __LINUX__
using Task.Monitor.Gui.Controls.InstalledApps;
using Task.Monitor.System.Controls.ListView;
using Task.Monitor.System.Services.InstalledApps;

namespace Task.Monitor.Tests.Gui.Controls.InstalledApps;

public sealed partial class InstalledAppsControlTests
{
    [Fact]
    public void Detail_Pane_Fits_Every_Row_With_The_Package()
    {
        InstalledAppsControl ctrl = CreateControl();

        ctrl.Sample(SnapshotWith(Packaged("Calculator", "gnome-calculator (dpkg)", "/usr/bin/gnome-calculator")));
        ctrl.Draw();

        ListView detail = ctrl.Controls.OfType<ListView>().Single(view => view.HeaderText == "DETAIL");

        // The border and the column headers take 3 lines.
        Assert.Equal(8, detail.Items.Count);
        Assert.Equal(detail.Items.Count + 3, detail.Height);
        Assert.Contains("/usr/bin/gnome-calculator", CapturedOutput());

        ctrl.Unload();
    }

    [Fact]
    public void Draws_The_Package_In_The_Detail_Pane()
    {
        InstalledAppsControl ctrl = CreateControl();

        ctrl.Sample(SnapshotWith(Packaged("Calculator", "gnome-calculator (dpkg)", "/usr/bin/gnome-calculator")));
        ctrl.Draw();

        string output = CapturedOutput();

        Assert.Contains("Package", output);
        Assert.Contains("gnome-calculator (dpkg)", output);

        ctrl.Unload();
    }

    [Fact]
    public void Filter_Matches_The_Package_And_Its_Manager()
    {
        InstalledAppsControl ctrl = CreateControl();

        ctrl.Sample(SnapshotWith(
            Packaged("Calculator", "gnome-calculator (dpkg)", "/usr/bin/gnome-calculator"),
            Packaged("Firefox", "firefox (snap)", "/snap/firefox/current"),
            App("My Script")));
        ctrl.Draw();

        ListKeys.ApplyFilter(ctrl, "dpkg");
        runContextHelper.terminal.Invocations.Clear();
        ctrl.Draw();

        string output = CapturedOutput();

        Assert.Contains("Filter: dpkg (1 of 3)", output);
        Assert.Contains("Calculator", output);
        Assert.DoesNotContain("Firefox", output);

        ctrl.Unload();
    }

    private static InstalledApp Packaged(
        string name,
        string package,
        string location)
    {
        InstalledApp app = App(name, installLocation: location);
        app.Package = package;

        return app;
    }

    [Fact]
    public void Shows_A_Launcher_Without_A_Package_As_Not_Available()
    {
        InstalledAppsControl ctrl = CreateControl();

        ctrl.Sample(SnapshotWith(App("My Script", version: null, installLocation: "/home/alice/bin/my-script")));
        ctrl.Draw();

        ListView     detail  = ctrl.Controls.OfType<ListView>().Single(view => view.HeaderText == "DETAIL");
        ListViewItem package = detail.Items.Cast<ListViewItem>().Single(row => row.SubItems[0].Text == "Package");

        Assert.Equal("N/A", package.SubItems[1].Text);

        ctrl.Unload();
    }
}
#endif
