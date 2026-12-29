#if __LINUX__
using Task.Monitor.System.Services.Common;
using Task.Monitor.System.Services.Startup;
using Unit = global::Task.Monitor.System.Services.Startup.SystemdStartupUnits.Unit;

namespace Task.Monitor.System.Services.Tests.Startup;

public sealed partial class StartupServiceTests : IDisposable
{
    private const string SystemText = "[Desktop Entry]\nType=Application\nName=Backup Monitor\nExec=/usr/libexec/deja-dup/deja-dup-monitor\n";

    private static readonly string[] sudoUser = ["--user", "--machine=alice@.host"];

    private readonly List<IReadOnlyList<string>> systemctlCalls = [];

    private string? root;

    private AutostartTarget Autostart(string? systemText = SystemText, string? userText = null)
    {
        string userPath   = Path.Combine(
            Root,
            "home",
            ".config",
            "autostart",
            "backup.desktop");

        string systemPath = Path.Combine(
            Root,
            "etc",
            "xdg",
            "autostart",
            "backup.desktop");

        if (systemText is not null) {
            Directory.CreateDirectory(Path.GetDirectoryName(systemPath)!);
            File.WriteAllText(systemPath, systemText);
        }

        if (userText is not null) {
            Directory.CreateDirectory(Path.GetDirectoryName(userPath)!);
            File.WriteAllText(userPath, userText);
        }

        return new AutostartTarget(userPath, systemText is null ? null : systemPath);
    }

    [Fact]
    public void BuildAutostartEntry_Gives_The_Users_Own_Entry_User_Scope()
    {
        DesktopEntry description = DesktopEntry.Parse("mine.desktop", "/home/alice/.config/autostart/mine.desktop", "[Desktop Entry]\nExec=mine\n")!;

        StartupEntry entry = StartupService.BuildAutostartEntry(
            new XdgAutostart.Entry(
                "mine.desktop",
                description,
                description.Path,
                SystemFile: null,
                TurnedOff: false),
            "/home/alice/.config/autostart",
            [],
            searchPath: null,
            publisher: null);

        Assert.Equal(("mine", StartupEntryScope.User, StartupEntryState.Enabled, description.Path), (entry.Name, entry.Scope, entry.State, entry.Origin));
    }

    [Fact]
    public void BuildAutostartEntry_Names_The_Entry_In_The_Users_Language()
    {
        DesktopEntry description = DesktopEntry.Parse(
            "backup.desktop",
            "/etc/xdg/autostart/backup.desktop",
            "[Desktop Entry]\nName=Backup Monitor\nName[de]=Sicherungsmonitor\nExec=true --monitor\n")!;

        StartupEntry entry = StartupService.BuildAutostartEntry(
            new XdgAutostart.Entry(
                "backup.desktop",
                description,
                "/home/alice/.config/autostart/backup.desktop",
                "/etc/xdg/autostart/backup.desktop",
                TurnedOff: true),
            "/home/alice/.config/autostart",
            ["de"],
            "/usr/bin:/bin",
            "Ubuntu Developers");

        Assert.Equal(
            ("Sicherungsmonitor", "true --monitor", "Ubuntu Developers", StartupEntrySource.Autostart, StartupEntryScope.Machine, StartupEntryState.Disabled, "/etc/xdg/autostart/backup.desktop"),
            (entry.Name, entry.Command, entry.Publisher, entry.Source, entry.Scope, entry.State, entry.Origin));

        Assert.EndsWith("/true", entry.ExecutablePath);
        Assert.Equal(new AutostartTarget("/home/alice/.config/autostart/backup.desktop", "/etc/xdg/autostart/backup.desktop"), entry.Autostart);
    }

    [Fact]
    public void BuildUnitEntry_Describes_A_Unit_Enabled_For_Every_User()
    {
        StartupEntry entry = StartupService.BuildUnitEntry(
            new Unit(
                "pipewire.socket",
                true,
                true,
                "/usr/bin/pipewire -c pipewire.conf",
                "/usr/lib/systemd/user/pipewire.socket"),
            "Ubuntu Developers");

        Assert.Equal(
            ("pipewire.socket", "/usr/bin/pipewire -c pipewire.conf", "/usr/bin/pipewire", StartupEntrySource.SystemdUnit, StartupEntryScope.Machine, StartupEntryState.Enabled),
            (entry.Name, entry.Command, entry.ExecutablePath, entry.Source, entry.Scope, entry.State));

        Assert.Equal(new SystemdUnitTarget("pipewire.socket", ForEveryUser: true), entry.Unit);
    }

    [Fact]
    public void BuildUnitEntry_Gives_A_Disabled_Unit_User_Scope_And_No_Program_For_A_Unit_Name()
    {
        StartupEntry entry = StartupService.BuildUnitEntry(new Unit(
            "cleaner.timer",
            false,
            false,
            "cleaner.service",
            null), publisher: null);

        Assert.Equal((StartupEntryScope.User, StartupEntryState.Disabled, null, "cleaner.timer"), (entry.Scope, entry.State, entry.ExecutablePath, entry.Origin));
    }

    public void Dispose()
    {
        if (root is not null) {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void ParseEnvironment_Reads_Each_Variable()
    {
        Dictionary<string, string> variables = StartupService.ParseEnvironment("XDG_CURRENT_DESKTOP=ubuntu:GNOME\nXDG_CONFIG_DIRS=/etc/xdg/xdg-ubuntu:/etc/xdg\nnot a variable\n=empty\n");

        Assert.Equal(["XDG_CURRENT_DESKTOP", "XDG_CONFIG_DIRS"], variables.Keys);
        Assert.Equal("ubuntu:GNOME", variables["XDG_CURRENT_DESKTOP"]);
        Assert.Empty(StartupService.ParseEnvironment(null));
    }

    private string Root => root ??= Directory.CreateTempSubdirectory("taskmon-startup-").FullName;

    [Fact]
    public void SetAutostartEnabled_Changes_Nothing_Of_An_Entry_That_Is_Gone() =>
        Assert.Equal(StartupToggleResult.NotFound, StartupService.SetAutostartEnabled(Autostart(systemText: null), enabled: false));

    [Fact]
    public void SetAutostartEnabled_Keeps_The_Users_Changes_To_A_System_Entry()
    {
        string          changed = SystemText.Replace("deja-dup-monitor", "deja-dup-monitor --quiet");
        AutostartTarget target  = Autostart(userText: XdgAutostart.WithHidden(changed));

        Assert.Equal(StartupToggleResult.Succeeded, StartupService.SetAutostartEnabled(target, enabled: true));
        Assert.Equal(changed, File.ReadAllText(target.UserPath));
    }

    [Fact]
    public void SetAutostartEnabled_Puts_Hidden_In_The_Users_Own_Entry_And_Takes_It_Out_Again()
    {
        AutostartTarget target = Autostart(systemText: null, userText: SystemText);

        Assert.Equal(StartupToggleResult.Succeeded, StartupService.SetAutostartEnabled(target, enabled: false));
        Assert.Equal(XdgAutostart.WithHidden(SystemText), File.ReadAllText(target.UserPath));

        Assert.Equal(StartupToggleResult.Succeeded, StartupService.SetAutostartEnabled(target, enabled: true));
        Assert.Equal(SystemText, File.ReadAllText(target.UserPath));
    }

    [Fact]
    public void SetAutostartEnabled_Turns_A_System_Entry_Off_With_A_User_File_And_On_By_Deleting_It()
    {
        AutostartTarget target = Autostart();

        Assert.Equal(StartupToggleResult.Succeeded, StartupService.SetAutostartEnabled(target, enabled: false));
        Assert.Equal(XdgAutostart.TurnOffFile, File.ReadAllText(target.UserPath));

        Assert.Equal(StartupToggleResult.Succeeded, StartupService.SetAutostartEnabled(target, enabled: true));
        Assert.False(File.Exists(target.UserPath));
        Assert.Equal(SystemText, File.ReadAllText(target.SystemPath!));
    }

    [Fact]
    public void SetAutostartEnabled_Turns_On_An_Entry_Its_Package_Ships_Off_With_A_User_Copy()
    {
        AutostartTarget target = Autostart(systemText: SystemText + "X-GNOME-Autostart-enabled=false\n");

        Assert.Equal(StartupToggleResult.Succeeded, StartupService.SetAutostartEnabled(target, enabled: true));
        Assert.Equal(SystemText, File.ReadAllText(target.UserPath));
    }

    [Fact]
    public void SetAutostartEnabled_Turns_On_An_Unchanged_Copy_By_Deleting_It()
    {
        AutostartTarget target = Autostart(userText: XdgAutostart.WithHidden(SystemText));

        Assert.Equal(StartupToggleResult.Succeeded, StartupService.SetAutostartEnabled(target, enabled: true));
        Assert.False(File.Exists(target.UserPath));
    }

    [Fact]
    public void SetUnitEnabled_Checks_The_Change_Took()
    {
        Assert.Equal(
            StartupToggleResult.Failed,
            StartupService.SetUnitEnabled(
                new SystemdUnitTarget("pipewire.service", ForEveryUser: false),
                false,
                false,
                ["--user"],
                Systemctl("enabled")));

        Assert.Equal(
            StartupToggleResult.NotFound,
            StartupService.SetUnitEnabled(
                new SystemdUnitTarget("gone.service", ForEveryUser: false),
                false,
                false,
                ["--user"],
                Systemctl(null)));

        Assert.Equal(
            StartupToggleResult.Failed,
            StartupService.SetUnitEnabled(
                new SystemdUnitTarget("pipewire.service", ForEveryUser: false),
                false,
                false,
                ["--user"],
                _ => null));
    }

    [Fact]
    public void SetUnitEnabled_Enables_A_Unit_For_The_User()
    {
        Assert.Equal(
            StartupToggleResult.Succeeded,
            StartupService.SetUnitEnabled(
                new SystemdUnitTarget("syncthing.service", ForEveryUser: false),
                true,
                true,
                sudoUser,
                Systemctl("enabled")));

        Assert.Equal(
            [
                ["--user", "--machine=alice@.host", "enable", "syncthing.service"],
                ["--user", "--machine=alice@.host", "list-unit-files", "--plain", "--no-legend", "--no-pager", "--full", "syncthing.service"]
            ],
            systemctlCalls);
    }

    [Fact]
    public void SetUnitEnabled_Needs_Root_To_Disable_A_Unit_For_Every_User()
    {
        SystemdUnitTarget unit = new("pipewire.service", ForEveryUser: true);

        Assert.Equal(StartupToggleResult.AccessDenied, StartupService.SetUnitEnabled(
            unit,
            false,
            false,
            ["--user"],
            Systemctl("enabled")));

        Assert.Empty(systemctlCalls);

        Assert.Equal(StartupToggleResult.Succeeded, StartupService.SetUnitEnabled(
            unit,
            false,
            true,
            sudoUser,
            Systemctl("disabled")));

        Assert.Equal(
            [
                ["--global", "disable", "pipewire.service"],
                ["--user", "--machine=alice@.host", "disable", "pipewire.service"],
                ["--user", "--machine=alice@.host", "list-unit-files", "--plain", "--no-legend", "--no-pager", "--full", "pipewire.service"]
            ],
            systemctlCalls);
    }

    [Fact]
    public void Should_Give_Each_Linux_Entry_What_Turns_It_On_And_Off()
    {
        ServiceController controller = new() { Delay = MinimumDelay };
        using SnapshotRecorder snapshots = new(controller);

        controller.AddService(new StartupService { Delay = MinimumDelay });
        controller.Start();

        SystemSnapshot? latest = snapshots.WaitFor(snapshot => snapshot.Startup is not null);
        controller.Stop();

        foreach (StartupEntry entry in latest!.Startup!.Specs.Entries) {
            Assert.Equal(entry.Source == StartupEntrySource.Autostart, entry.Autostart is not null);
            Assert.Equal(entry.Source == StartupEntrySource.SystemdUnit, entry.Unit is not null);
            Assert.NotEmpty(entry.Origin);
        }
    }

    [Theory]
    [InlineData("snap.firmware-updater.firmware-notifier.timer", "firmware-updater")]
    [InlineData("snap.prompting-client.daemon.service", "prompting-client")]
    [InlineData("snapd.session-agent.socket", null)]
    [InlineData("snap.service", null)]
    [InlineData("pipewire.service", null)]
    public void SnapName_Reads_The_Snap_From_Its_Unit_Name(string unit, string? expected) =>
        Assert.Equal(expected, StartupService.SnapName(unit));

    private Func<IReadOnlyList<string>, string?> Systemctl(string? state) =>
        arguments => {
            systemctlCalls.Add(arguments);

            return arguments.Contains("list-unit-files")
                ? state is null ? string.Empty : $"{arguments[^1]} {state} enabled\n"
                : string.Empty;
        };
}
#endif
