#if __LINUX__
using Task.Monitor.System.Services.Common;
using Task.Monitor.System.Services.SystemdServices;
using Xunit.Abstractions;

namespace Task.Monitor.System.Services.Tests.SystemdServices;

public sealed class SystemdServiceLookupTests(ITestOutputHelper output)
{
    private const string ListUnits =
        "ssh.service                 loaded    active   running OpenBSD Secure Shell server\n" +
        "systemd-binfmt.service      loaded    active   exited  Set Up Additional Binary Formats\n" +
        "getty@tty1.service          loaded    active   running Getty on tty1\n" +
        "auto-cpufreq.service        not-found inactive dead    auto-cpufreq.service\n" +
        "snapd.service               loaded    failed   failed  Snap Daemon\n";

    private const string ListUnitFiles =
        "apt-daily.service           static          -\n" +
        "getty@.service              enabled         enabled\n" +
        "dbus-org.freedesktop.network1.service alias -\n" +
        "snapd.service               enabled         enabled\n" +
        "ssh.service                 enabled         enabled\n" +
        "systemd-binfmt.service      static          -\n";

    private sealed class FakeSystemctl
    {
        public List<string[]> Calls { get; } = [];

        public string? Invoke(IReadOnlyList<string> arguments)
        {
            string[] call = [.. arguments];

            Calls.Add(call);

            if (call.Contains("list-units")) {
                return Units;
            }

            if (call.Contains("list-unit-files")) {
                return ListUnitFiles;
            }

            if (call.Contains("--property=UnitsLoadTimestampMonotonic")) {
                return Stamp + "\n";
            }

            return string.Join("\n\n", call.SkipWhile(argument => !argument.StartsWith("--property=", StringComparison.Ordinal)).Skip(1).Select(Show));
        }

        private static string Show(string name) => name switch {
            "ssh.service"        => "Id=ssh.service\nMainPID=4242\nUser=\nType=notify\nExecMainCode=0\nExecMainStatus=0\n" +
                                    "ExecStart={ path=/usr/sbin/sshd ; argv[]=/usr/sbin/sshd -D ; ignore_errors=no ; pid=4242 }\n" +
                                    "FragmentPath=/usr/lib/systemd/system/ssh.service\nUnitFileState=enabled",
            "getty@tty1.service" => "Id=getty@tty1.service\nMainPID=900\nUnitFileState=enabled\nType=idle",
            "apt-daily.service"  => "Id=apt-daily.service\nDescription=Daily apt download activities\nActiveState=inactive\nSubState=dead\n" +
                                    "ExecMainCode=1\nExecMainStatus=0\nType=oneshot\nUnitFileState=static",
            "snapd.service"      => "Id=snapd.service\nExecMainCode=2\nExecMainStatus=9\nUnitFileState=enabled",
                               _ => $"Id={name}\nMainPID=0"
        };

        public string[] Shown => [.. Calls
            .Where(call => call.Contains("show") && !call.Contains("--value"))
            .SelectMany(call => call.Where(argument => argument.EndsWith(".service", StringComparison.Ordinal)))];

        public string Stamp { get; set; } = "1000";

        public string Units { get; set; } = ListUnits;
    }

    [Fact]
    public void BuildService_Names_The_Account_A_Service_Runs_As()
    {
        SystemdServiceLookup.UnitDetails details = Details() with { User = "" };

        Assert.Equal("root", SystemdServiceLookup.BuildService(
            SystemdScope.System,
            "a.service",
            null,
            null,
            details,
            "alice").User);

        Assert.Equal("alice", SystemdServiceLookup.BuildService(
            SystemdScope.User,
            "a.service",
            null,
            null,
            details,
            "alice").User);

        Assert.Equal("www-data", SystemdServiceLookup.BuildService(
            SystemdScope.System,
            "a.service",
            null,
            null,
            details with { User = "www-data" },
            "alice").User);

        // systemd names a dynamic user after its unit.
        Assert.Equal("a", SystemdServiceLookup.BuildService(
            SystemdScope.System,
            "a.service",
            null,
            null,
            details with { DynamicUser = true },
            "alice").User);
    }

    [Fact]
    public void BuildService_Prefers_The_Unit_Lists_Over_A_Units_Cached_Details()
    {
        SystemdServiceLookup.LoadedUnit loaded = new(
            "a.service",
            "loaded",
            "active",
            "running",
            "From list-units");

        SystemdServiceInfo service = SystemdServiceLookup.BuildService(
            SystemdScope.System,
            "a.service",
            loaded,
            "disabled",
            Details() with { Description = "From show", UnitFileState = "enabled" },
            "alice");

        Assert.Equal(("From list-units", "disabled", SystemdStartType.Manual), (service.Description, service.UnitFileState, service.StartType));
        Assert.Equal((SystemdServiceStatus.Running, "active", "running"), (service.Status, service.ActiveState, service.SubState));
    }

    [Fact]
    public void BuildService_Takes_A_Masked_Units_State_From_Its_Load_State()
    {
        SystemdServiceLookup.LoadedUnit loaded = new(
            "a.service",
            "masked",
            "inactive",
            "dead",
            "a.service");

        SystemdServiceInfo service = SystemdServiceLookup.BuildService(
            SystemdScope.System,
            "a.service",
            loaded,
            null,
            null,
            "alice");

        Assert.Equal(("masked", SystemdStartType.Disabled), (service.UnitFileState, service.StartType));
    }

    [Theory]
    [InlineData(0, 0, null, null)]
    [InlineData(1, 0, 0, null)]
    [InlineData(1, 3, 3, null)]
    [InlineData(2, 15, null, 15)]
    [InlineData(3, 11, null, 11)]
    public void BuildService_Tells_An_Exit_Code_From_A_Signal(
        int  code,
        int  status,
        int? exitStatus,
        int? signal)
    {
        SystemdServiceInfo service = SystemdServiceLookup.BuildService(
            SystemdScope.System,
            "a.service",
            null,
            null,
            Details() with { ExecMainCode = code, ExecMainStatus = status },
            "alice");

        Assert.Equal((exitStatus, signal), (service.LastExitStatus, service.LastSignal));
    }

    private static SystemdServiceLookup.UnitDetails Details() =>
        new(
            Name:           "a.service",
            Description:    "A service",
            LoadState:      "loaded",
            ActiveState:    "inactive",
            SubState:       "dead",
            UnitFileState:  "static",
            MainPid:        0,
            FragmentPath:   "/usr/lib/systemd/system/a.service",
            Command:        "/usr/bin/a",
            User:           null,
            DynamicUser:    false,
            Type:           "simple",
            ExecMainCode:   0,
            ExecMainStatus: 0);

    [SkippableFact]
    public void GetServices_Lists_This_Machines_Services_And_A_Second_Scan_Describes_Only_What_Changed()
    {
        Skip.IfNot(Directory.Exists(SystemdServiceLookup.BootedMarker), "not booted with systemd");

        SystemdScanCache cache = new();
        List<string>     first = [];

        List<SystemdServiceInfo> services = SystemdServiceLookup.GetServices(cache, refresh: false, first);
        first.ForEach(output.WriteLine);

        Assert.Contains(services, service => service is { Scope: SystemdScope.System, Status: SystemdServiceStatus.Running, ProcessId: > 0 });
        Assert.All(services, service => Assert.False(service.Name.EndsWith("@.service", StringComparison.Ordinal)));

        List<string> second = [];
        SystemdServiceLookup.GetServices(cache, refresh: false, second);
        second.ForEach(output.WriteLine);

        // A unit can change state between the two scans, but not most of them.
        int described = second.Where(note => note.Contains("services OK", StringComparison.Ordinal))
            .Sum(note => int.Parse(note[(note.LastIndexOf(" of ", StringComparison.Ordinal) + 4)..].Split(' ')[0]));

        Assert.True(described < services.Count / 10, $"{described} of {services.Count} described again");
    }

    [Fact]
    public void ParseCommand_Takes_The_Argument_List()
    {
        Assert.Equal(
            "/usr/sbin/sshd -D",
            SystemdServiceLookup.ParseCommand("{ path=/usr/sbin/sshd ; argv[]=/usr/sbin/sshd -D ; ignore_errors=no ; start_time=[n/a] ; pid=0 }"));

        Assert.Equal("/usr/bin/x --last", SystemdServiceLookup.ParseCommand("{ path=/usr/bin/x ; argv[]=/usr/bin/x --last }"));
        Assert.Null(SystemdServiceLookup.ParseCommand("{ path=/usr/bin/x }"));
        Assert.Null(SystemdServiceLookup.ParseCommand(""));
        Assert.Null(SystemdServiceLookup.ParseCommand(null));
    }

    [Fact]
    public void ParseShow_Reads_Each_Units_Block_And_Keeps_The_First_Command()
    {
        const string text =
            "Id=apt-daily.service\nDescription=Daily apt download activities\nLoadState=loaded\nActiveState=inactive\n" +
            "SubState=dead\nUnitFileState=static\nMainPID=0\nType=oneshot\nExecMainCode=1\nExecMainStatus=0\n" +
            "ExecStart={ path=/usr/lib/apt/apt.systemd.daily ; argv[]=/usr/lib/apt/apt.systemd.daily update ; pid=1 }\n" +
            "ExecStart={ path=/usr/bin/true ; argv[]=/usr/bin/true ; pid=2 }\nUser=\nDynamicUser=no\n\n" +
            "Id=systemd-resolved.service\nMainPID=812\nUser=systemd-resolve\nDynamicUser=yes\n\n" +
            "Description=a block without an Id is skipped\n";

        List<SystemdServiceLookup.UnitDetails> units = SystemdServiceLookup.ParseShow(text);

        Assert.Equal(["apt-daily.service", "systemd-resolved.service"], units.Select(unit => unit.Name));

        SystemdServiceLookup.UnitDetails apt = units[0];

        Assert.Equal(("Daily apt download activities", "loaded", "inactive", "dead", "static"), (apt.Description, apt.LoadState, apt.ActiveState, apt.SubState, apt.UnitFileState));
        Assert.Equal(("/usr/lib/apt/apt.systemd.daily update", "oneshot", 1, 0), (apt.Command, apt.Type, apt.ExecMainCode, apt.ExecMainStatus));
        Assert.Equal((812, "systemd-resolve", true), (units[1].MainPid, units[1].User, units[1].DynamicUser));
    }

    [Fact]
    public void ParseUnitFiles_Reads_The_State_With_Or_Without_A_Preset_Column()
    {
        Dictionary<string, string> unitFiles = SystemdServiceLookup.ParseUnitFiles(
            "ssh.service      enabled  enabled\n" +
            "cron.service     disabled\n" +
            "short\n");

        Assert.Equal(2, unitFiles.Count);
        Assert.Equal(("enabled", "disabled"), (unitFiles["ssh.service"], unitFiles["cron.service"]));
    }

    [Fact]
    public void ParseUnits_Keeps_The_Rest_Of_The_Line_As_The_Description()
    {
        List<SystemdServiceLookup.LoadedUnit> units = SystemdServiceLookup.ParseUnits(ListUnits + "short line\n");

        Assert.Equal(5, units.Count);

        Assert.Equal(new SystemdServiceLookup.LoadedUnit(
            "ssh.service",
            "loaded",
            "active",
            "running",
            "OpenBSD Secure Shell server"), units[0]);

        Assert.Equal("Set Up Additional Binary Formats", units[1].Description);
    }

    [Theory]
    [InlineData(1000u, null, null, 1000u)]
    [InlineData(0u, "1000", null, 1000u)]
    [InlineData(0u, null, "1001", 1001u)]
    [InlineData(0u, "0", null, 0u)]
    [InlineData(0u, "junk", null, 0u)]
    [InlineData(0u, null, null, 0u)]
    public void ResolveUid_Acts_For_The_User_Who_Ran_Sudo_Or_Pkexec(
        uint    euid,
        string? sudoUid,
        string? pkexecUid,
        uint    expected) =>
        Assert.Equal(expected, TargetUser.ResolveUid(euid, sudoUid, pkexecUid));

    private static List<SystemdServiceInfo> Scan(
        FakeSystemctl               systemctl,
        SystemdScanCache.ScopeState state,
        bool                        refresh       = false,
        Func<int, bool>?            processExists = null,
        List<string>?               notes         = null) =>
        SystemdServiceLookup.ScanScope(
            SystemdScope.System,
            state,
            refresh,
            [],
            systemctl.Invoke,
            processExists ?? (_ => true),
            "alice",
            notes ?? []);

    [Fact]
    public void ScanScope_Describes_A_Unit_Again_Once_Its_Main_Process_Is_Gone()
    {
        FakeSystemctl               systemctl = new();
        SystemdScanCache.ScopeState state     = new();

        Scan(systemctl, state);
        systemctl.Calls.Clear();

        // ssh restarted between two polls: still running, under a new process.
        Scan(systemctl, state, processExists: pid => pid != 4242);

        Assert.Equal(["ssh.service"], systemctl.Shown);
    }

    [Fact]
    public void ScanScope_Describes_A_Unit_Again_Once_Its_State_Changes()
    {
        FakeSystemctl               systemctl = new();
        SystemdScanCache.ScopeState state     = new();

        Scan(systemctl, state);
        systemctl.Calls.Clear();

        systemctl.Units = ListUnits.Replace("ssh.service                 loaded    active   running", "ssh.service loaded deactivating stop-sigterm");

        SystemdServiceInfo ssh = Scan(systemctl, state).Single(service => service.Name == "ssh.service");

        Assert.Equal(["ssh.service"], systemctl.Shown);
        Assert.Equal((SystemdServiceStatus.StopPending, "stop-sigterm"), (ssh.Status, ssh.SubState));
    }

    [Fact]
    public void ScanScope_Lists_Loaded_Units_And_Unit_Files_But_Not_Templates_Aliases_Or_Missing_Units()
    {
        List<string> notes = [];

        List<SystemdServiceInfo> services = Scan(new FakeSystemctl(), new SystemdScanCache.ScopeState(), notes: notes);

        Assert.Equal(
            ["apt-daily.service", "getty@tty1.service", "snapd.service", "ssh.service", "systemd-binfmt.service"],
            services.Select(service => service.Name));

        SystemdServiceInfo ssh = services.Single(service => service.Name == "ssh.service");

        Assert.Equal((SystemdServiceStatus.Running, 4242, SystemdStartType.Automatic), (ssh.Status, ssh.ProcessId, ssh.StartType));
        Assert.Equal(("/usr/sbin/sshd -D", "root", "/usr/lib/systemd/system/ssh.service"), (ssh.Command, ssh.User, ssh.UnitPath));

        // apt-daily isn't loaded: its description and state come from systemctl show.
        SystemdServiceInfo apt = services.Single(service => service.Name == "apt-daily.service");

        Assert.Equal(("Daily apt download activities", SystemdServiceStatus.Stopped, SystemdStartType.OnDemand), (apt.Description, apt.Status, apt.StartType));
        Assert.Equal(0, apt.LastExitStatus);

        // An instance takes its unit file state from systemctl show, as list-unit-files lists only its template.
        Assert.Equal("enabled", services.Single(service => service.Name == "getty@tty1.service").UnitFileState);
        Assert.Equal((SystemdServiceStatus.Failed, 9), (services.Single(service => service.Name == "snapd.service").Status, services.Single(service => service.Name == "snapd.service").LastSignal));
        Assert.Equal(SystemdServiceStatus.Exited, services.Single(service => service.Name == "systemd-binfmt.service").Status);

        Assert.Equal(["system services OK, 5 listed: 4 loaded, 4 unit files, 5 of 5 described"], notes);
    }

    [Fact]
    public void ScanScope_Reads_The_Unit_Files_And_Details_Again_After_A_Reload_Or_A_Refresh()
    {
        FakeSystemctl               systemctl = new();
        SystemdScanCache.ScopeState state     = new();

        Scan(systemctl, state);
        systemctl.Calls.Clear();

        systemctl.Stamp = "2000";
        Scan(systemctl, state);

        Assert.Single(systemctl.Calls, call => call.Contains("list-unit-files"));
        Assert.Equal(5, systemctl.Shown.Length);

        systemctl.Calls.Clear();
        Scan(systemctl, state, refresh: true);

        Assert.Single(systemctl.Calls, call => call.Contains("list-unit-files"));
        Assert.Equal(5, systemctl.Shown.Length);
    }

    [Fact]
    public void ScanScope_Reports_A_Failed_Unit_List()
    {
        List<string> notes = [];

        List<SystemdServiceInfo> services = SystemdServiceLookup.ScanScope(
            SystemdScope.User,
            new SystemdScanCache.ScopeState(),
            false,
            ["--user"],
            _ => null,
            _ => true,
            "alice",
            notes);

        Assert.Empty(services);
        Assert.Equal(["user services FAILED, systemctl list-units didn't run"], notes);
    }

    [Fact]
    public void ScanScope_Runs_Only_The_Unit_List_And_Reload_Stamp_When_Nothing_Has_Changed()
    {
        FakeSystemctl               systemctl = new();
        SystemdScanCache.ScopeState state     = new();

        Scan(systemctl, state);

        Assert.Single(systemctl.Calls, call => call.Contains("list-unit-files"));
        Assert.Equal(5, systemctl.Shown.Length);

        systemctl.Calls.Clear();
        Scan(systemctl, state);

        Assert.Equal(2, systemctl.Calls.Count);
        Assert.Empty(systemctl.Shown);
        Assert.DoesNotContain(systemctl.Calls, call => call.Contains("list-unit-files"));
    }

    [Fact]
    public void ScopeArguments_Reach_The_Target_Users_Manager()
    {
        Assert.Empty(SystemdServiceLookup.ScopeArguments(
            SystemdScope.System,
            isRoot: true,
            isSessionOwner: false,
            "alice"));

        Assert.Equal(["--user"], SystemdServiceLookup.ScopeArguments(
            SystemdScope.User,
            isRoot: false,
            isSessionOwner: true,
            "alice"));

        Assert.Equal(["--user", "--machine=alice@.host"], SystemdServiceLookup.ScopeArguments(
            SystemdScope.User,
            isRoot: true,
            isSessionOwner: false,
            "alice"));

        // Root without sudo: root's own manager.
        Assert.Equal(["--user"], SystemdServiceLookup.ScopeArguments(
            SystemdScope.User,
            isRoot: true,
            isSessionOwner: true,
            "root"));
    }

    [Theory]
    [InlineData("enabled", SystemdStartType.Automatic)]
    [InlineData("enabled-runtime", SystemdStartType.Automatic)]
    [InlineData("linked", SystemdStartType.Automatic)]
    [InlineData("generated", SystemdStartType.Automatic)]
    [InlineData("disabled", SystemdStartType.Manual)]
    [InlineData("static", SystemdStartType.OnDemand)]
    [InlineData("indirect", SystemdStartType.OnDemand)]
    [InlineData("transient", SystemdStartType.OnDemand)]
    [InlineData("masked", SystemdStartType.Disabled)]
    [InlineData("masked-runtime", SystemdStartType.Disabled)]
    [InlineData("bad", SystemdStartType.Unknown)]
    [InlineData(null, SystemdStartType.Unknown)]
    public void ToStartType_Maps_The_Unit_File_State(string? state, SystemdStartType expected) =>
        Assert.Equal(expected, SystemdServiceLookup.ToStartType(state));

    [Theory]
    [InlineData("active", "running", SystemdServiceStatus.Running)]
    [InlineData("reloading", "reload", SystemdServiceStatus.Running)]
    [InlineData("active", "exited", SystemdServiceStatus.Exited)]
    [InlineData("activating", "auto-restart", SystemdServiceStatus.StartPending)]
    [InlineData("deactivating", "stop-sigterm", SystemdServiceStatus.StopPending)]
    [InlineData("inactive", "dead", SystemdServiceStatus.Stopped)]
    [InlineData("maintenance", "cleaning", SystemdServiceStatus.Stopped)]
    [InlineData("failed", "failed", SystemdServiceStatus.Failed)]
    [InlineData("other", "dead", SystemdServiceStatus.Unknown)]
    public void ToStatus_Maps_The_Active_And_Sub_State(string active, string sub, SystemdServiceStatus expected) =>
        Assert.Equal(expected, SystemdServiceLookup.ToStatus(active, sub));
}
#endif
