#if __LINUX__
using Task.Monitor.Cli.Utils;
using Task.Monitor.Gui.Controls.SystemdServices;
using Task.Monitor.System.Controls;
using Task.Monitor.System.Controls.ListView;
using Task.Monitor.System.Screens;
using Task.Monitor.System.Services;
using Task.Monitor.System.Services.SystemdServices;
using Task.Monitor.System.Tests.Controls;
using Task.Monitor.Tests.Common;

namespace Task.Monitor.Tests.Gui.Controls.SystemdServices;

public sealed class SystemdServicesControlTests : IDisposable
{
    private readonly RunContextHelper runContextHelper;
    private readonly RunContext       runContext;

    public SystemdServicesControlTests()
    {
        runContextHelper = new RunContextHelper();
        runContext       = runContextHelper.GetRunContext();
    }

    private string CapturedOutput() =>
        string.Concat(runContextHelper.terminal.Invocations
            .Where(invocation => invocation.Method.Name == "Write"
                && invocation.Arguments.Count == 1
                && invocation.Arguments[0] is string)
            .Select(invocation => (string)invocation.Arguments[0]!));

    [Fact]
    public void Constructor_With_Valid_Args_Initialises_Successfully()
    {
        SystemdServicesControl ctrl = new(runContext.ServiceController, runContext.Terminal, runContext.AppConfig);

        Assert.NotNull(ctrl);
    }

    private SystemdServicesControl CreateControl(int width = 180, int height = 50)
    {
        SystemdServicesControl ctrl = new(
            runContext.ServiceController,
            new ForwardingTerminal(runContext.Terminal),
            runContext.AppConfig) {
            Width  = width,
            Height = height
        };

        ctrl.Load();
        ctrl.Resize();
        return ctrl;
    }

    [Fact]
    public void Default_Sort_Is_By_Name()
    {
        SystemdServicesControl ctrl = CreateControl();
        ctrl.Sample(SnapshotWith(Service("bravo"), Service("alpha")));
        ctrl.Draw();

        string output = CapturedOutput();

        Assert.Contains("NAME\u2191", output);
        Assert.True(output.IndexOf("alpha", StringComparison.Ordinal) < output.IndexOf("bravo", StringComparison.Ordinal));

        ctrl.Unload();
    }

    [Fact]
    public void Descending_Sort_Reverses_The_Rows_And_The_Detail_Pane_Follows_The_Selection()
    {
        SystemdServicesControl ctrl = CreateControl();
        ctrl.Sample(SnapshotWith(Service("alpha"), Service("bravo")));
        ctrl.Draw();

        Assert.True(ListKeys.Press(ctrl, ConsoleKey.D));

        runContextHelper.terminal.Invocations.Clear();
        ctrl.Draw();

        string output = CapturedOutput();
        string detail = output[output.IndexOf("DETAIL", StringComparison.Ordinal)..];

        Assert.Contains("NAME\u2193", output);
        Assert.True(output.IndexOf("bravo", StringComparison.Ordinal) < output.IndexOf("alpha", StringComparison.Ordinal));
        Assert.Contains("bravo.service", detail);
        Assert.DoesNotContain("alpha.service", detail);

        ctrl.Unload();
    }

    [Fact]
    public void Describes_A_Signal_And_An_Exit_Code_In_The_Last_Exit_Row()
    {
        SystemdServicesControl ctrl = CreateControl();

        ctrl.Sample(SnapshotWith(Service("killed", status: SystemdServiceStatus.Stopped, lastSignal: 9)));
        ctrl.Draw();
        Assert.Contains("Signal 9", CapturedOutput());

        ctrl.Sample(SnapshotWith(Service("failed", status: SystemdServiceStatus.Failed, lastExitStatus: 1)));
        ctrl.Draw();
        Assert.Contains("Exit 1", CapturedOutput());

        ctrl.Unload();
    }

    [Fact]
    public void Detail_Pane_Follows_The_Selection_In_The_Filtered_List()
    {
        SystemdServicesControl ctrl = CreateControl();
        ctrl.Sample(SnapshotWith(
            Service("alpha",   command: "/usr/libexec/alpha"),
            Service("bravo",   command: "/usr/libexec/bravo"),
            Service("charlie", command: "/usr/libexec/charlie")));
        ctrl.Draw();

        ListKeys.ApplyFilter(ctrl, "charlie");
        runContextHelper.terminal.Invocations.Clear();
        ctrl.Draw();

        string output = CapturedOutput();
        Assert.Contains("/usr/libexec/charlie", output);
        Assert.DoesNotContain("/usr/libexec/alpha", output);

        ctrl.Unload();
    }

    [Fact]
    public void Detail_Rows_Use_The_Property_Colours()
    {
        runContext.AppConfig.Theme.PropertyKey   = ConsolePalette.Cyan;
        runContext.AppConfig.Theme.PropertyValue = ConsolePalette.Yellow;

        SystemdServicesControl ctrl = CreateControl();
        ctrl.Sample(SnapshotWith(Service("example", status: SystemdServiceStatus.Exited, unitPath: "/usr/lib/systemd/system/example.service")));

        ListView detail = ctrl.Controls.OfType<ListView>().Single(view => view.HeaderText == "DETAIL");

        Assert.NotEmpty(detail.Items);
        Assert.All(detail.Items.Cast<ListViewItem>(), row => {
            Assert.Equal(ConsolePalette.Cyan,   row.SubItems[0].ForegroundColor);
            Assert.Equal(ConsolePalette.Yellow, row.SubItems[1].ForegroundColor);
        });

        ctrl.Sample(SnapshotWith(Service("example", status: SystemdServiceStatus.Failed, lastExitStatus: 1)));

        foreach (string field in new[] { "Status", "Last Exit" }) {
            ListViewItem row = detail.Items.Cast<ListViewItem>().Single(item => item.SubItems[0].Text == field);
            Assert.Equal(ConsolePalette.Cyan, row.SubItems[0].ForegroundColor);
            Assert.Equal(runContext.AppConfig.Theme.StatusError, row.SubItems[1].ForegroundColor);
        }

        ctrl.Unload();
    }

    public void Dispose() => Control.RedrawEnabled = true;

    [Fact]
    public void Draws_A_Detail_Pane_For_The_Selected_Service()
    {
        SystemdServicesControl ctrl = CreateControl();

        ctrl.Sample(SnapshotWith(Service(
            "ssh",
            processId:     4242,
            startType:     SystemdStartType.Automatic,
            unitFileState: "enabled",
            description:   "OpenBSD Secure Shell server",
            command:       "/usr/sbin/sshd -D",
            type:          "notify",
            unitPath:      "/usr/lib/systemd/system/ssh.service")));

        ctrl.Draw();

        string output = CapturedOutput();

        foreach (string fragment in new[] {
            "FIELD", "VALUE", "Name", "Description", "Scope", "Status", "Startup Type", "Last Exit", "Type",
            "Command", "Log On As", "Path",
            "ssh.service", "OpenBSD Secure Shell server", "Machine", "Running (4242)", "Automatic (enabled)", "notify",
            "/usr/sbin/sshd -D", "root", "/usr/lib/systemd/system/ssh.service"
        }) {
            Assert.Contains(fragment, output);
        }

        ctrl.Unload();
    }

    [Fact]
    public void Draws_The_Column_Headers_And_A_Row_Per_Service()
    {
        SystemdServicesControl ctrl = CreateControl();

        ctrl.Sample(SnapshotWith(
            Service(
                "sshd",
                processId: 321,
                startType: SystemdStartType.Automatic,
                unitFileState: "enabled"),
            Service("binfmt", status: SystemdServiceStatus.Exited, startType: SystemdStartType.OnDemand),
            Service(
                "cups",
                status: SystemdServiceStatus.Stopped,
                startType: SystemdStartType.Manual,
                unitFileState: "disabled"),
            Service(
                "alsa-utils",
                status: SystemdServiceStatus.Stopped,
                startType: SystemdStartType.Disabled,
                unitFileState: "masked"),
            Service("snapd", status: SystemdServiceStatus.Failed, scope: SystemdScope.User),
            Service("restarting", status: SystemdServiceStatus.StartPending)));

        ctrl.Draw();

        string output = CapturedOutput();

        foreach (string fragment in new[] {
            "NAME", "SCOPE", "STATUS", "STARTUP TYPE", "DESCRIPTION",
            "Running (321)", "Exited", "Stopped", "Failed", "Start Pending",
            "Automatic", "On Demand", "Manual", "Disabled", "Machine", "User"
        }) {
            Assert.Contains(fragment, output);
        }

        // The list leaves the .service suffix off; the detail pane names the unit in full.
        string list = output[..output.IndexOf("DETAIL", StringComparison.Ordinal)];

        Assert.DoesNotContain("sshd.service", list);

        ctrl.Unload();
    }

    [Fact]
    public void Draws_The_Empty_Text_Before_A_Snapshot_Arrives()
    {
        SystemdServicesControl ctrl = CreateControl();
        ctrl.Draw();

        Assert.Contains("Gathering systemd services", CapturedOutput());

        ctrl.Unload();
    }

    [Fact]
    public void Escape_Clears_The_Filter()
    {
        SystemdServicesControl ctrl = CreateControl();
        ctrl.Sample(SnapshotWith(Service("alpha"), Service("bravo"), Service("charlie")));
        ctrl.Draw();
        ListKeys.ApplyFilter(ctrl, "bravo");

        Assert.True(ListKeys.Press(ctrl, ConsoleKey.Escape));

        runContextHelper.terminal.Invocations.Clear();
        ctrl.Draw();

        string output = CapturedOutput();
        Assert.Contains("alpha", output);
        Assert.Contains("charlie", output);
        Assert.DoesNotContain("Filter:", output);

        ctrl.Unload();
    }

    [Fact]
    public void Filter_Matches_A_Process_Id()
    {
        SystemdServicesControl ctrl = CreateControl();
        ctrl.Sample(SnapshotWith(
            Service("alpha", processId: 4321),
            Service("bravo", processId: 999)));
        ctrl.Draw();

        ListKeys.ApplyFilter(ctrl, "4321");
        runContextHelper.terminal.Invocations.Clear();
        ctrl.Draw();

        Assert.Contains("alpha", CapturedOutput());
        Assert.DoesNotContain("bravo", CapturedOutput());

        ctrl.Unload();
    }

    [Fact]
    public void Filter_Matches_Systemds_Own_State_Words()
    {
        SystemdServicesControl ctrl = CreateControl();

        ctrl.Sample(SnapshotWith(
            Service(
                "alpha",
                status: SystemdServiceStatus.Stopped,
                startType: SystemdStartType.Disabled,
                unitFileState: "masked"),
            Service(
                "bravo",
                status: SystemdServiceStatus.StartPending,
                activeState: "activating",
                subState: "auto-restart"),
            Service("charlie")));

        ctrl.Draw();

        ListKeys.ApplyFilter(ctrl, "masked");
        runContextHelper.terminal.Invocations.Clear();
        ctrl.Draw();

        Assert.Contains("Filter: masked (1 of 3)", CapturedOutput());
        Assert.Contains("alpha", CapturedOutput());

        Assert.True(ListKeys.Press(ctrl, ConsoleKey.Escape));
        ListKeys.ApplyFilter(ctrl, "auto-restart");
        runContextHelper.terminal.Invocations.Clear();
        ctrl.Draw();

        Assert.Contains("Filter: auto-restart (1 of 3)", CapturedOutput());
        Assert.Contains("bravo", CapturedOutput());

        ctrl.Unload();
    }

    [Fact]
    public void Filter_Shows_Only_Matching_Rows_And_The_Match_Count_In_The_Title()
    {
        SystemdServicesControl ctrl = CreateControl();
        ctrl.Sample(SnapshotWith(Service("alpha"), Service("bravo"), Service("charlie")));
        ctrl.Draw();

        ListKeys.ApplyFilter(ctrl, "bravo");
        runContextHelper.terminal.Invocations.Clear();
        ctrl.Draw();

        string output = CapturedOutput();
        Assert.Contains("Filter: bravo (1 of 3)", output);
        Assert.Contains("bravo", output);
        Assert.DoesNotContain("alpha", output);
        Assert.DoesNotContain("charlie", output);

        ctrl.Unload();
    }

    [Fact]
    public void Footer_Shows_The_Clear_Hint_Only_While_Filtered_And_Counts_All_Entries()
    {
        SystemdServicesControl ctrl = CreateControl();
        ctrl.Sample(SnapshotWith(
            Service("alpha"),
            Service("bravo", status: SystemdServiceStatus.Stopped),
            Service("charlie")));
        ctrl.Draw();

        Assert.Contains("r Refresh   s Sort   f Filter   ↑ ↓", VisibleOutput());
        Assert.DoesNotContain("esc Clear Filter", VisibleOutput());

        ListKeys.ApplyFilter(ctrl, "bravo");
        runContextHelper.terminal.Invocations.Clear();
        ctrl.Draw();

        string output = VisibleOutput();
        Assert.Contains("2 running / 3 total", output);
        Assert.Contains("r Refresh   s Sort   f Filter   esc Clear Filter   ↑ ↓", output);

        ctrl.Unload();
    }

    [Fact]
    public void HasFocus_Survives_The_OnGotFocus_Redirect()
    {
        ForwardingTerminal terminal = new(runContext.Terminal);
        Screen screen               = new(terminal) { Width = 180, Height = 50 };

        SystemdServicesControl ctrl = new(runContext.ServiceController, terminal, runContext.AppConfig) {
            Width  = 180,
            Height = 50
        };

        screen.Controls.Add(ctrl);
        ctrl.Load();
        ctrl.Resize();
        ctrl.SetFocus();

        Assert.False(ctrl.Focused);
        Assert.True(ctrl.HasFocus);

        ctrl.Unload();
    }

    [Fact]
    public void Ignores_A_Snapshot_With_No_Systemd_Services_Info()
    {
        SystemdServicesControl ctrl = CreateControl();

        ctrl.Sample(new SystemSnapshot());
        ctrl.Draw();

        Assert.Contains("Gathering systemd services", CapturedOutput());

        ctrl.Unload();
    }

    private static ListViewSubItem ListStatusCell(SystemdServicesControl ctrl, string name) =>
        ctrl.Controls.OfType<ListView>()
            .Where(view => view.HeaderText != "DETAIL")
            .SelectMany(view => view.Items.Cast<ListViewItem>())
            .Single(row => row.SubItems[0].Text == name)
            .SubItems[2];

    [Fact]
    public void R_Without_A_Registered_SystemdServicesService_Does_Not_Throw()
    {
        SystemdServicesControl ctrl = CreateControl();
        ctrl.Draw();

        bool handled = false;

        ctrl.KeyPressed(new ConsoleKeyInfo(
            'r',
            ConsoleKey.R,
            false,
            false,
            false), ref handled);

        Assert.True(handled);

        ctrl.Unload();
    }

    private static SystemdServiceInfo Service(
        string               name,
        SystemdServiceStatus status         = SystemdServiceStatus.Running,
        int                  processId      = 100,
        SystemdStartType     startType      = SystemdStartType.OnDemand,
        string?              unitFileState  = "static",
        SystemdScope         scope          = SystemdScope.System,
        string?              description    = null,
        string               activeState    = "active",
        string               subState       = "running",
        int?                 lastExitStatus = null,
        int?                 lastSignal     = null,
        string?              command        = "/usr/libexec/example",
        string?              type           = "simple",
        string?              unitPath       = null) =>
        new() {
            Name           = $"{name}.service",
            Scope          = scope,
            Description    = description ?? $"The {name} service",
            Status         = status,
            ActiveState    = activeState,
            SubState       = subState,
            StartType      = startType,
            UnitFileState  = unitFileState,
            ProcessId      = status == SystemdServiceStatus.Running ? processId : 0,
            Command        = command,
            User           = scope == SystemdScope.System ? "root" : "alice",
            Type           = type,
            UnitPath       = unitPath,
            LastExitStatus = lastExitStatus,
            LastSignal     = lastSignal
        };

    [Fact]
    public void Shows_No_Services_As_Not_Available_Once_Scanned()
    {
        SystemdServicesControl ctrl = CreateControl();

        ctrl.Sample(SnapshotWith());
        ctrl.Draw();

        Assert.Contains("N/A", CapturedOutput());
        Assert.DoesNotContain("Gathering systemd services", CapturedOutput());

        ctrl.Unload();
    }

    [Fact]
    public void Shows_The_Pending_Sub_State_In_The_Detail_Pane()
    {
        SystemdServicesControl ctrl = CreateControl();

        ctrl.Sample(SnapshotWith(Service(
            "restarting",
            status: SystemdServiceStatus.StartPending,
            activeState: "activating",
            subState: "auto-restart")));

        ctrl.Draw();

        Assert.Contains("Start Pending (auto-restart)", CapturedOutput());

        ctrl.Unload();
    }

    [Fact]
    public void Shows_The_Running_And_Total_Counts_In_The_Header()
    {
        SystemdServicesControl ctrl = CreateControl();

        ctrl.Sample(SnapshotWith(
            Service("a"),
            Service("b", status: SystemdServiceStatus.Exited),
            Service("c", status: SystemdServiceStatus.Stopped)));
        ctrl.Draw();

        Assert.Contains("1 running / 3 total", CapturedOutput());

        ctrl.Unload();
    }

    private static SystemSnapshot SnapshotWith(params SystemdServiceInfo[] services) =>
        new() { SystemdServices = new SystemdServicesInfo { Specs = new SystemdServicesSpecs { Services = [.. services] } } };

    [Fact]
    public void Status_Colours_Mark_Running_Failed_And_Pending_Services_Only()
    {
        SystemdServicesControl ctrl = CreateControl();

        ctrl.Sample(SnapshotWith(
            Service("running"),
            Service("failed", status: SystemdServiceStatus.Failed),
            Service("pending", status: SystemdServiceStatus.StopPending),
            Service("stopped", status: SystemdServiceStatus.Stopped),
            Service("exited", status: SystemdServiceStatus.Exited)));

        Assert.Equal(runContext.AppConfig.Theme.StatusOk,           ListStatusCell(ctrl, "running").ForegroundColor);
        Assert.Equal(runContext.AppConfig.Theme.StatusError,        ListStatusCell(ctrl, "failed").ForegroundColor);
        Assert.Equal(runContext.AppConfig.Theme.StatusWarning,      ListStatusCell(ctrl, "pending").ForegroundColor);
        Assert.Equal(runContext.AppConfig.Theme.ListViewForeground, ListStatusCell(ctrl, "stopped").ForegroundColor);
        Assert.Equal(runContext.AppConfig.Theme.ListViewForeground, ListStatusCell(ctrl, "exited").ForegroundColor);

        ctrl.Unload();
    }

    [Fact]
    public void Updates_The_Detail_Pane_When_The_Selection_Moves()
    {
        SystemdServicesControl ctrl = CreateControl();

        ctrl.Sample(SnapshotWith(
            Service("first"),
            Service("second", unitPath: "/etc/systemd/system/second.service")));
        ctrl.Draw();
        runContextHelper.terminal.Invocations.Clear();

        bool handled = false;

        ctrl.KeyPressed(new ConsoleKeyInfo(
            '\0',
            ConsoleKey.DownArrow,
            false,
            false,
            false), ref handled);

        Assert.Contains("/etc/systemd/system/second.service", CapturedOutput());

        ctrl.Unload();
    }

    private string VisibleOutput() => AnsiTestHelper.StripColours(CapturedOutput());
}
#endif
