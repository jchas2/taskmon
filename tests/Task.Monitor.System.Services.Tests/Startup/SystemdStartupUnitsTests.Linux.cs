#if __LINUX__
using Task.Monitor.System.Services.Startup;
using Unit = global::Task.Monitor.System.Services.Startup.SystemdStartupUnits.Unit;

namespace Task.Monitor.System.Services.Tests.Startup;

public sealed class SystemdStartupUnitsTests : IDisposable
{
    private const string UserUnitFiles =
        "pipewire.service                 enabled         enabled\n" +
        "pipewire.socket                  enabled         enabled\n" +
        "launchpadlib-cache-clean.timer   enabled         enabled\n" +
        "syncthing.service                enabled         enabled\n" +
        "runtime.service                  enabled-runtime enabled\n" +
        "gamemoded.service                disabled        enabled\n" +
        "wireplumber@.service             disabled        enabled\n" +
        "dbus.service                     static          -\n" +
        "masked.service                   masked          enabled\n" +
        "dbus-org.bluez.obex.service      alias           -\n" +
        "app-update\\x2dnotifier@autostart.service generated -\n";

    private const string GlobalUnitFiles =
        "pipewire.service                 enabled  enabled\n" +
        "pipewire.socket                  enabled  enabled\n" +
        "launchpadlib-cache-clean.timer   enabled  enabled\n" +
        "syncthing.service                disabled enabled\n";

    private const string Show =
        "Id=pipewire.service\nTriggers=\nFragmentPath=/usr/lib/systemd/user/pipewire.service\n" +
        "ExecStart={ path=/usr/bin/pipewire ; argv[]=/usr/bin/pipewire ; ignore_errors=no ; start_time=[n/a] }\n\n" +
        "Id=pipewire.socket\nTriggers=pipewire.service\nFragmentPath=/usr/lib/systemd/user/pipewire.socket\n\n" +
        "Id=launchpadlib-cache-clean.timer\nTriggers=cache-cleaner.service\nFragmentPath=/usr/lib/systemd/user/launchpadlib-cache-clean.timer\n\n" +
        "Id=launchpadlib-cache-clean.service\nTriggers=\nFragmentPath=\n\n";

    private readonly List<IReadOnlyList<string>> calls  = [];
    private readonly string                      folder = Directory.CreateTempSubdirectory("taskmon-units-").FullName;

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private List<Unit> Find(SystemdStartupUnits units, List<string>? notes = null) =>
        units.Find(
            ["--user"],
            [folder],
            Systemctl,
            notes ?? []);

    [Fact]
    public void Find_Asks_About_The_Services_Sockets_And_Timers_Start_In_One_Call()
    {
        Find(new SystemdStartupUnits());

        IReadOnlyList<string> show = Assert.Single(calls, arguments => arguments.Contains("show"));

        Assert.Equal(
            ["gamemoded.service", "launchpadlib-cache-clean.timer", "pipewire.service", "pipewire.socket", "runtime.service", "syncthing.service", "launchpadlib-cache-clean.service"],
            show.Skip(4));
    }

    [Fact]
    public void Find_Lists_Enabled_And_Disabled_Units_With_Their_Commands()
    {
        List<string> notes = [];

        List<Unit> units = Find(new SystemdStartupUnits(), notes);

        Assert.Equal(
            [
                new Unit(
                    "gamemoded.service",
                    false,
                    false,
                    null,
                    null),
                new Unit(
                    "launchpadlib-cache-clean.timer",
                    true,
                    true,
                    "cache-cleaner.service",
                    "/usr/lib/systemd/user/launchpadlib-cache-clean.timer"),
                new Unit(
                    "pipewire.service",
                    true,
                    true,
                    "/usr/bin/pipewire",
                    "/usr/lib/systemd/user/pipewire.service"),
                new Unit(
                    "pipewire.socket",
                    true,
                    true,
                    "/usr/bin/pipewire",
                    "/usr/lib/systemd/user/pipewire.socket"),
                new Unit(
                    "runtime.service",
                    true,
                    false,
                    null,
                    null),
                new Unit(
                    "syncthing.service",
                    true,
                    false,
                    null,
                    null)
            ],
            units);

        Assert.Equal(["systemd user units OK, 6 listed: 5 enabled, 3 of them for every user"], notes);
    }

    [Fact]
    public void Find_Notes_A_Failure_And_Tries_Again_Next_Scan()
    {
        SystemdStartupUnits units = new();
        List<string>        notes = [];

        Assert.Empty(units.Find(
            ["--user"],
            [folder],
            _ => null,
            notes));

        Assert.Equal(["systemd user units FAILED, systemctl list-unit-files didn't run"], notes);

        Assert.NotEmpty(Find(units));
    }

    [Fact]
    public void Find_Reads_The_Units_Again_After_Some_Scans_Even_Without_A_Change()
    {
        SystemdStartupUnits units = new();

        Find(units);
        int firstCalls = calls.Count;

        for (int scan = 0; scan < 15; scan++) {
            Find(units);
        }

        Assert.Equal(2 * firstCalls, calls.Count);
    }

    [Fact]
    public void Find_Reads_The_Units_Again_Only_When_A_Folder_Changes()
    {
        SystemdStartupUnits units = new();

        Find(units);
        int firstCalls = calls.Count;

        Find(units);
        Assert.Equal(firstCalls, calls.Count);

        Directory.CreateDirectory(Path.Combine(folder, "default.target.wants"));
        Find(units);
        Assert.Equal(2 * firstCalls, calls.Count);
    }

    [Fact]
    public void FolderStamp_Changes_When_A_Wants_Folder_Gains_A_Link()
    {
        string wants = Directory.CreateDirectory(Path.Combine(folder, "default.target.wants")).FullName;

        Directory.SetLastWriteTimeUtc(wants, new DateTime(
            2026,
            1,
            1,
            0,
            0,
            0,
            DateTimeKind.Utc));

        string before = SystemdStartupUnits.FolderStamp([folder, Path.Combine(folder, "missing")]);

        File.CreateSymbolicLink(Path.Combine(wants, "syncthing.service"), "/usr/lib/systemd/user/syncthing.service");

        Assert.NotEqual(before, SystemdStartupUnits.FolderStamp([folder, Path.Combine(folder, "missing")]));
    }

    [Theory]
    [InlineData("pipewire.socket", "pipewire.service")]
    [InlineData("ubuntu-insights-upload.timer", "ubuntu-insights-upload.service")]
    [InlineData("ubuntu-report.path", "ubuntu-report.service")]
    [InlineData("pipewire.service", null)]
    [InlineData("default.target", null)]
    public void SameNamedService_Is_The_Service_A_Socket_Timer_Or_Path_Starts(string unit, string? expected) =>
        Assert.Equal(expected, SystemdStartupUnits.SameNamedService(unit));

    private string? Systemctl(IReadOnlyList<string> arguments)
    {
        calls.Add(arguments);

        return arguments switch {
            ["--user", "list-unit-files", ..]   => UserUnitFiles,
            ["--global", "list-unit-files", ..] => GlobalUnitFiles,
            ["--user", "show", ..]              => Show,
                                              _ => null
        };
    }

    [Fact]
    public void UnitFolders_Follow_The_User_Unit_Search_Path()
    {
        string[] system = ["/etc/systemd/user", "/run/user/1000/systemd/user", "/run/systemd/user"];
        string[] vendor = ["/usr/local/lib/systemd/user", "/usr/local/share/systemd/user", "/usr/lib/systemd/user", "/usr/share/systemd/user"];

        Assert.Equal(
            ["/home/alice/.config/systemd/user", .. system, "/home/alice/.local/share/systemd/user", .. vendor],
            SystemdStartupUnits.UnitFolders(
                "/home/alice",
                configHome: null,
                dataHome: null,
                1000));

        // The usual folders are watched too, as the user's systemd manager may not use Task Monitor's.
        Assert.Equal(
            ["/cfg/systemd/user", "/home/alice/.config/systemd/user", .. system, "/data/systemd/user", "/home/alice/.local/share/systemd/user", .. vendor],
            SystemdStartupUnits.UnitFolders(
                "/home/alice",
                "/cfg",
                "/data",
                1000));
    }
}
#endif
