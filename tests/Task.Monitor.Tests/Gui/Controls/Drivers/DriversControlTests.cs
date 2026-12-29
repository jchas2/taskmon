using Task.Monitor.Cli.Utils;
using Task.Monitor.Gui.Controls.Drivers;
using Task.Monitor.System.Controls;
using Task.Monitor.System.Controls.ListView;
using Task.Monitor.System.Screens;
using Task.Monitor.System.Services;
using Task.Monitor.System.Services.Drivers;
using Task.Monitor.System.Tests.Controls;
using Task.Monitor.Tests.Common;
using Xunit.Abstractions;

namespace Task.Monitor.Tests.Gui.Controls.Drivers;

public sealed class DriversControlTests : IDisposable
{
    private readonly ITestOutputHelper outputHelper;
    private readonly RunContextHelper  runContextHelper;
    private readonly RunContext        runContext;

    public DriversControlTests(ITestOutputHelper outputHelper)
    {
        this.outputHelper = outputHelper;
        runContextHelper  = new RunContextHelper();
        runContext        = runContextHelper.GetRunContext();
    }

    [Theory]
    [InlineData(DriverStatus.Running)]
    [InlineData(DriverStatus.Loaded)]
    public void A_Running_Driver_Shows_Its_Status_In_The_Ok_Status_Colour(DriverStatus running)
    {
        runContext.AppConfig.Theme.StatusOk = ConsolePalette.Magenta;
        DriversControl ctrl = CreateControl();
        ctrl.Sample(SnapshotWith(Driver("Disk Driver", status: running)));

        Assert.Equal(ConsolePalette.Magenta, ListPaneTestHelper.SelectedStatusCell(ctrl).ForegroundColor);

        ctrl.Unload();
    }

    [Fact]
    public void A_Stopped_Driver_Shows_Its_Status_In_The_Warning_Status_Colour()
    {
        DriversControl ctrl = CreateControl();
        ctrl.Sample(SnapshotWith(Driver("Disk Driver", status: DriverStatus.Stopped)));

        Assert.Equal(
            runContext.AppConfig.Theme.StatusWarning,
            ListPaneTestHelper.SelectedStatusCell(ctrl).ForegroundColor);

        ctrl.Unload();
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
        DriversControl ctrl = new(
            runContext.ServiceController, runContext.Terminal, runContext.AppConfig);

        Assert.NotNull(ctrl);
    }

    private DriversControl CreateControl(int width = 160, int height = 40)
    {
        DriversControl ctrl = new(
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
    public void Descending_Sort_Reverses_The_Rows_And_The_Detail_Pane_Follows_The_Selection()
    {
        DriversControl ctrl = CreateControl();
        ctrl.Sample(SnapshotWith(
            Driver("Alpha Driver"),
            Driver("Bravo Driver")));
        ctrl.Draw();

        Assert.True(ListKeys.Press(ctrl, ConsoleKey.D));

        runContextHelper.terminal.Invocations.Clear();
        ctrl.Draw();
        
        string output = CapturedOutput();
        string detail = output[output.IndexOf("DETAIL", StringComparison.Ordinal)..];

        Assert.Contains("NAME\u2193", output);
        Assert.True(output.IndexOf("Bravo Driver", StringComparison.Ordinal) < output.IndexOf("Alpha Driver", StringComparison.Ordinal));
        Assert.Contains("Bravo Driver", detail);
        Assert.DoesNotContain("Alpha Driver", detail);

        ctrl.Unload();
    }

    [Fact]
    public void Detail_Pane_Follows_The_Selection_In_The_Filtered_List()
    {
        DriversControl ctrl = CreateControl();
        ctrl.Sample(SnapshotWith(
            Driver("Alpha Driver", imagePath: @"C:\a\alpha.sys", status: DriverStatus.Running),
            Driver("Bravo Driver", imagePath: @"C:\b\bravo.sys", status: DriverStatus.Stopped),
            Driver("Charlie Driver", imagePath: @"C:\c\charlie.sys", status: DriverStatus.Running)));
        ctrl.Draw();

        ListKeys.ApplyFilter(ctrl, "charlie");
        runContextHelper.terminal.Invocations.Clear();
        ctrl.Draw();

        string output = CapturedOutput();
        Assert.Contains("charlie.sys", output);
        Assert.DoesNotContain("alpha.sys", output);

        ctrl.Unload();
    }

    [Fact]
    public void Detail_Rows_Use_The_Property_Colours()
    {
        runContext.AppConfig.Theme.PropertyKey        = ConsolePalette.Cyan;
        runContext.AppConfig.Theme.PropertyValue      = ConsolePalette.Yellow;
        runContext.AppConfig.Theme.StatusOk           = ConsolePalette.Magenta;
        runContext.AppConfig.Theme.StatusWarning      = ConsolePalette.Red;

        DriversControl ctrl = CreateControl();
        ctrl.Sample(SnapshotWith(Driver("Disk Driver", publisher: "Microsoft Corporation")));

        ListView detail = ListPaneTestHelper.Detail(ctrl);

        Assert.NotEmpty(detail.Items);
        Assert.All(detail.Items.Cast<ListViewItem>(), row => {
            Assert.Equal(ConsolePalette.Cyan, row.SubItems[0].ForegroundColor);
            Assert.Equal(
                row.SubItems[0].Text == "Status" ? ConsolePalette.Magenta : ConsolePalette.Yellow,
                row.SubItems[1].ForegroundColor);
        });

        ctrl.Sample(SnapshotWith(Driver("Disk Driver", status: DriverStatus.Stopped)));

        ListViewItem status = detail.Items.Cast<ListViewItem>().Single(row => row.SubItems[0].Text == "Status");
        Assert.Equal(ConsolePalette.Cyan, status.SubItems[0].ForegroundColor);
        Assert.Equal(ConsolePalette.Red,  status.SubItems[1].ForegroundColor);

        ctrl.Unload();
    }

    public void Dispose() => Control.RedrawEnabled = true;

    [Fact]
    public void Draws_A_Detail_Pane_For_The_Selected_Driver()
    {
        DriversControl ctrl = CreateControl();

        const string longPath =
            @"C:\Windows\System32\DriverStore\FileRepository\acpipagr.inf_amd64_d1093347a27ff89c\acpipagr.sys";

        ctrl.Sample(SnapshotWith(
            Driver("ACPI Processor Aggregator Driver", imagePath: longPath, publisher: "Microsoft Corporation"),
            Driver("Volume Manager Driver")));
        ctrl.Draw();

        string output = CapturedOutput();

        foreach (string fragment in new[] {
            "FIELD", "VALUE", "Name", "Status", "Startup Type", "Version", "Publisher", "Path",
            "ACPI Processor Aggregator Driver", "Running", "Boot Start", "Microsoft Corporation", longPath
        }) {
            Assert.Contains(fragment, output);
        }

        ctrl.Unload();
    }

    [Fact]
    public void Draws_A_Kernel_Modules_Description_In_The_Detail_Pane()
    {
        DriversControl ctrl = CreateControl();

        ctrl.Sample(SnapshotWith(Driver(
            "snd_seq_dummy",
            status: DriverStatus.Loaded,
            startType: DriverStartType.OnDemand,
            imagePath: "/lib/modules/7.4.0/kernel/sound/core/seq/snd-seq-dummy.ko",
            description: "ALSA sequencer MIDI-through client")));

        ctrl.Draw();

        string output = CapturedOutput();

        Assert.Contains("Description", output);
        Assert.Contains("ALSA sequencer MIDI-through client", output);

        // A driver without one has no Description row.
        runContextHelper.terminal.Invocations.Clear();
        ctrl.Sample(SnapshotWith(Driver("Volume Manager Driver")));
        ctrl.Draw();

        Assert.DoesNotContain("Description", CapturedOutput());

        ctrl.Unload();
    }

    [Fact]
    public void Draws_The_Column_Headers_And_A_Row_Per_Driver()
    {
        DriversControl ctrl = CreateControl();

        ctrl.Sample(SnapshotWith(
            Driver(
                "Microsoft ACPI Driver",
                status: DriverStatus.Running,
                startType: DriverStartType.BootStart,
                imagePath: @"C:\Windows\System32\drivers\ACPI.sys",
                version: "10.0.26100.9278"),
            Driver(
                "3ware",
                status: DriverStatus.Stopped,
                startType: DriverStartType.ManualStart,
                imagePath: @"C:\Windows\System32\drivers\3ware.sys",
                version: "5.1.0.51")));

        ctrl.Draw();

        string output = CapturedOutput();

        foreach (string fragment in new[] {
            "NAME", "VERSION", "STATUS", "START TYPE", "PATH",
            "Microsoft ACPI Driver", "Running", "Boot Start", "10.0.26100.9278", "ACPI.sys",
            "3ware", "Stopped", "Manual", "5.1.0.51",
        }) {
            Assert.Contains(fragment, output);
        }

        ctrl.Unload();
        MockInvocationsHelper.WriteInvocations(runContextHelper.terminal.Invocations, outputHelper);
    }

    [Fact]
    public void Draws_The_Empty_Text_Before_A_Snapshot_Arrives()
    {
        DriversControl ctrl = CreateControl();
        ctrl.Draw();

        Assert.Contains("Gathering drivers", CapturedOutput());

        ctrl.Unload();
    }

    [Fact]
    public void Draws_The_Kext_Status_And_Start_Type()
    {
        DriversControl ctrl = CreateControl();

        ctrl.Sample(SnapshotWith(
            Driver(
                "IOKit USB host family",
                status: DriverStatus.Loaded,
                startType: DriverStartType.BootStart,
                imagePath: "/System/Library/Extensions/IOUSBHostFamily.kext",
                version: "1.2"),
            Driver(
                "HighPointRR",
                status: DriverStatus.NotLoaded,
                startType: DriverStartType.OnDemand,
                imagePath: "/Library/Extensions/HighPointRR.kext",
                version: "1.1.12")));

        ctrl.Draw();

        string output = CapturedOutput();

        foreach (string fragment in new[] { "Loaded", "Not Loaded", "On Demand" }) {
            Assert.Contains(fragment, output);
        }

        ctrl.Unload();
    }

    private static DriverInfo Driver(
        string          displayName,
        string          name             = "Drv",
        DriverStatus    status           = DriverStatus.Running,
        DriverStartType startType        = DriverStartType.BootStart,
        bool            delayedAutoStart = false,
        string?         imagePath        = @"C:\Windows\System32\drivers\drv.sys",
        string?         version          = "10.0.26100.1150",
        string?         publisher        = null,
        string?         description      = null) =>
        new() {
            Name             = name,
            DisplayName      = displayName,
            Description      = description,
            Status           = status,
            StartType        = startType,
            DelayedAutoStart = delayedAutoStart,
            ImagePath        = imagePath,
            Version          = version,
            Publisher        = publisher
        };

    [Fact]
    public void Escape_Clears_The_Filter()
    {
        DriversControl ctrl = CreateControl();
        ctrl.Sample(SnapshotWith(
            Driver("Alpha Driver", imagePath: @"C:\a\alpha.sys", status: DriverStatus.Running),
            Driver("Bravo Driver", imagePath: @"C:\b\bravo.sys", status: DriverStatus.Stopped),
            Driver("Charlie Driver", imagePath: @"C:\c\charlie.sys", status: DriverStatus.Running)));
        ctrl.Draw();
        ListKeys.ApplyFilter(ctrl, "bravo");

        Assert.True(ListKeys.Press(ctrl, ConsoleKey.Escape));

        runContextHelper.terminal.Invocations.Clear();
        ctrl.Draw();

        string output = CapturedOutput();
        Assert.Contains("Alpha Driver", output);
        Assert.Contains("Charlie Driver", output);
        Assert.DoesNotContain("Filter:", output);

        ctrl.Unload();
    }

    [Fact]
    public void Escape_Closes_The_Sort_Picker_Before_Clearing_The_Filter()
    {
        DriversControl ctrl = CreateControl();
        ctrl.Sample(SnapshotWith(Driver("Alpha Driver"), Driver("Bravo Driver")));
        ctrl.Draw();
        ListKeys.ApplyFilter(ctrl, "alpha");

        ListKeys.Press(ctrl, ConsoleKey.S);
        Assert.Contains("SORT BY", CapturedOutput());

        Assert.True(ListKeys.Press(ctrl, ConsoleKey.Escape));
        runContextHelper.terminal.Invocations.Clear();
        ctrl.Draw();

        Assert.DoesNotContain("SORT BY", CapturedOutput());
        Assert.Contains("Filter: alpha (1 of 2)", CapturedOutput());

        Assert.True(ListKeys.Press(ctrl, ConsoleKey.Escape));
        runContextHelper.terminal.Invocations.Clear();
        ctrl.Draw();

        Assert.DoesNotContain("Filter:", CapturedOutput());

        ctrl.Unload();
    }

    [Fact]
    public void Filter_And_Sort_Combine()
    {
        DriversControl ctrl = CreateControl();

        ctrl.Sample(SnapshotWith(
            Driver("Alpha Driver", version: "9.1"),
            Driver("Bravo Driver", version: "10.0"),
            Driver("Charlie Driver", version: "9.10"),
            Driver("Delta Filter", version: "11.0", imagePath: @"C:\Windows\System32\delta.sys")));

        ctrl.Draw();

        ListKeys.ApplyFilter(ctrl, "driver");
        ListKeys.Press(ctrl, ConsoleKey.S);
        ListKeys.Press(ctrl, ConsoleKey.DownArrow);
        ListKeys.Press(ctrl, ConsoleKey.Enter);
        ListKeys.Press(ctrl, ConsoleKey.D);

        runContextHelper.terminal.Invocations.Clear();
        ctrl.Draw();

        string output = CapturedOutput();
        int bravo     = output.IndexOf("Bravo Driver", StringComparison.Ordinal);
        int charlie   = output.IndexOf("Charlie Driver", StringComparison.Ordinal);
        int alpha     = output.IndexOf("Alpha Driver", StringComparison.Ordinal);

        Assert.Contains("Filter: driver (3 of 4)", output);
        Assert.Contains("VERSION\u2193", output);
        Assert.DoesNotContain("Delta Filter", output);
        Assert.True(bravo < charlie && charlie < alpha);

        ctrl.Unload();
    }

    [Fact]
    public void Filter_Shows_Only_Matching_Rows_And_The_Match_Count_In_The_Title()
    {
        DriversControl ctrl = CreateControl();
        ctrl.Sample(SnapshotWith(
            Driver("Alpha Driver", imagePath: @"C:\a\alpha.sys", status: DriverStatus.Running),
            Driver("Bravo Driver", imagePath: @"C:\b\bravo.sys", status: DriverStatus.Stopped),
            Driver("Charlie Driver", imagePath: @"C:\c\charlie.sys", status: DriverStatus.Running)));
        ctrl.Draw();

        ListKeys.ApplyFilter(ctrl, "bravo");
        runContextHelper.terminal.Invocations.Clear();
        ctrl.Draw();

        string output = CapturedOutput();
        Assert.Contains("Filter: bravo (1 of 3)", output);
        Assert.Contains("Bravo Driver", output);
        Assert.DoesNotContain("Alpha Driver", output);
        Assert.DoesNotContain("Charlie Driver", output);

        ctrl.Unload();
    }

    [Fact]
    public void Filter_With_No_Matches_Shows_No_Matches_Instead_Of_Gathering()
    {
        DriversControl ctrl = CreateControl();
        ctrl.Sample(SnapshotWith(Driver("Alpha Driver")));
        ctrl.Draw();

        ListKeys.ApplyFilter(ctrl, "zzz");
        runContextHelper.terminal.Invocations.Clear();
        ctrl.Draw();

        Assert.Contains("No matches", CapturedOutput());
        Assert.DoesNotContain("Gathering drivers", CapturedOutput());

        ctrl.Unload();
    }

    [Fact]
    public void Footer_Shows_The_Clear_Hint_Only_While_Filtered_And_Counts_All_Entries()
    {
        DriversControl ctrl = CreateControl();
        ctrl.Sample(SnapshotWith(
            Driver("Alpha Driver", imagePath: @"C:\a\alpha.sys", status: DriverStatus.Running),
            Driver("Bravo Driver", imagePath: @"C:\b\bravo.sys", status: DriverStatus.Stopped),
            Driver("Charlie Driver", imagePath: @"C:\c\charlie.sys", status: DriverStatus.Running)));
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
        Screen screen               = new(terminal) { Width = 160, Height = 40 };

        DriversControl ctrl = new(runContext.ServiceController, terminal, runContext.AppConfig) {
            Width  = 160,
            Height = 40
        };

        screen.Controls.Add(ctrl);
        ctrl.Load();
        ctrl.Resize();
        ctrl.SetFocus();

        // DriversControl contains a child control DriversView - OnGotFocus redirects to DriversView.
        Assert.False(ctrl.Focused);
        Assert.True(ctrl.HasFocus);

        ctrl.Unload();
    }

    [Fact]
    public void Ignores_A_Snapshot_With_No_Drivers_Info()
    {
        DriversControl ctrl = CreateControl();

        ctrl.Sample(new SystemSnapshot());
        ctrl.Draw();

        Assert.Contains("Gathering drivers", CapturedOutput());

        ctrl.Unload();
    }

    [Fact]
    public void Rebuilds_The_Rows_When_The_Driver_Set_Changes()
    {
        DriversControl ctrl = CreateControl();

        ctrl.Sample(SnapshotWith(Driver("Only")));
        ctrl.Draw();
        runContextHelper.terminal.Invocations.Clear();

        ctrl.Sample(SnapshotWith(Driver("Only"), Driver("Added")));
        ctrl.Draw();

        Assert.Contains("Added", CapturedOutput());

        ctrl.Unload();
    }

    [Fact]
    public void R_Without_A_Registered_DriversService_Does_Not_Throw()
    {
        DriversControl ctrl = CreateControl();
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

    [Fact]
    public void Shows_Loaded_Kexts_In_The_Running_Count()
    {
        DriversControl ctrl = CreateControl();

        ctrl.Sample(SnapshotWith(
            Driver("A", status: DriverStatus.Loaded),
            Driver("B", status: DriverStatus.NotLoaded)));
        ctrl.Draw();

        Assert.Contains("1 running / 2 total", CapturedOutput());

        ctrl.Unload();
    }

    [Fact]
    public void Shows_The_Running_And_Total_Counts_In_The_Header()
    {
        DriversControl ctrl = CreateControl();

        ctrl.Sample(SnapshotWith(
            Driver("A", status: DriverStatus.Running),
            Driver("B", status: DriverStatus.Stopped),
            Driver("C", status: DriverStatus.Running)));
        ctrl.Draw();

        Assert.Contains("2 running / 3 total", CapturedOutput());

        ctrl.Unload();
    }

    private static SystemSnapshot SnapshotWith(params DriverInfo[] drivers) =>
        new() { Drivers = new DriversInfo { Specs = new DriversSpecs { Drivers = [.. drivers] } } };

    [Fact]
    public void Sort_Picker_Narrows_The_List_And_Keeps_The_Detail_Pane_Full_Width()
    {
        DriversControl ctrl = CreateControl(width: 160);
        ctrl.Sample(SnapshotWith(Driver("Alpha Driver")));
        ctrl.Draw();

        ListKeys.Press(ctrl, ConsoleKey.S);

        ListView driversView = ctrl.Controls.OfType<ListView>().First();
        ListView detailView  = ctrl.Controls.OfType<ListView>().Single(view => view.HeaderText == "DETAIL");

        Assert.Equal(21,  driversView.X);
        Assert.Equal(139, driversView.Width);
        Assert.Equal(0,   detailView.X);
        Assert.Equal(160, detailView.Width);

        ctrl.Unload();
    }

    [Fact]
    public void Updates_The_Detail_Pane_When_The_Selection_Moves()
    {
        DriversControl ctrl = CreateControl();

        ctrl.Sample(SnapshotWith(
            Driver("ACPI"),
            Driver("3ware", imagePath: @"C:\Windows\System32\drivers\3ware.sys")));
        ctrl.Draw();
        runContextHelper.terminal.Invocations.Clear();

        bool handled = false;

        ctrl.KeyPressed(new ConsoleKeyInfo(
            '\0',
            ConsoleKey.DownArrow,
            false,
            false,
            false), ref handled);

        Assert.Contains(@"C:\Windows\System32\drivers\3ware.sys", CapturedOutput());

        ctrl.Unload();
    }

    private string VisibleOutput() => AnsiTestHelper.StripColours(CapturedOutput());
}
