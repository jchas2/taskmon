#if __LINUX__
using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.SystemdServices;

// The services of the system's manager and of the target user's, from systemctl's plain text
// tables, which every systemd version prints (its JSON output needs systemd 246 or later).
// list-units gives each loaded unit's state and is cheap, so it runs on every poll.
// list-unit-files adds the installed units that aren't loaded, and each unit file's state; it costs
// most of a second, so it runs only at start, on a refresh and after the manager reloads its units,
// as systemctl enable and package installs make it do. systemctl show describes a unit, again only
// once its state changes.
internal static class SystemdServiceLookup
{
    // systemd keeps its runtime state here, and the folder exists only when systemd booted the
    // machine (sd_booted(3)).
    internal const string BootedMarker = "/run/systemd/system";

    // What systemctl show reads for each unit.
    internal const string ShowProperties =
        "Id,Description,LoadState,ActiveState,SubState,UnitFileState,MainPID,FragmentPath,ExecStart,User,DynamicUser,Type,ExecMainCode,ExecMainStatus";

    // How a unit's main process last ended, from waitid(2): it exited, was killed by a signal, or
    // was killed and dumped core.
    private const int CldDumped = 3;
    private const int CldExited = 1;
    private const int CldKilled = 2;

    // systemctl show takes this many units at a time, so one call doesn't run past its timeout.
    private const int ShowBatchSize = 200;
    private const int ShowTimeoutMs = 15000;

    private const string TemplateSuffix = "@.service";

    // Without a reload timestamp, as older systemd versions have, the unit files are read again
    // every this many polls instead.
    private const int UnitFilesEveryPolls = 40;

    private static readonly string[] listOptions    = ["--type=service", "--plain", "--no-legend", "--no-pager", "--full"];
    private static readonly string[] systemctlPaths = ["/usr/bin/systemctl", "/bin/systemctl"];

    internal sealed record LoadedUnit(
        string Name,
        string Load,
        string Active,
        string Sub,
        string Description);

    internal sealed record UnitDetails(
        string  Name,
        string? Description,
        string  LoadState,
        string  ActiveState,
        string  SubState,
        string? UnitFileState,
        int     MainPid,
        string? FragmentPath,
        string? Command,
        string? User,
        bool    DynamicUser,
        string? Type,
        int     ExecMainCode,
        int     ExecMainStatus);

    internal static SystemdServiceInfo BuildService(
        SystemdScope scope,
        string       name,
        LoadedUnit?  loaded,
        string?      unitFileState,
        UnitDetails? details,
        string?      userName)
    {
        string active = loaded?.Active ?? details?.ActiveState ?? "inactive";
        string sub    = loaded?.Sub ?? details?.SubState ?? "dead";
        string? state = NonEmpty(unitFileState) ?? NonEmpty(details?.UnitFileState) ?? (loaded?.Load == "masked" ? "masked" : null);

        SystemdServiceInfo service = new() {
            Name          = name,
            Scope         = scope,
            Description   = NonEmpty(loaded?.Description) ?? NonEmpty(details?.Description),
            Status        = ToStatus(active, sub),
            ActiveState   = active,
            SubState      = sub,
            StartType     = ToStartType(state),
            UnitFileState = state,
            ProcessId     = details?.MainPid ?? 0,
            Command       = details?.Command,
            Type          = NonEmpty(details?.Type),
            UnitPath      = NonEmpty(details?.FragmentPath)
        };

        service.User = NonEmpty(details?.User)
            ?? (details?.DynamicUser == true ? service.DisplayName : null)
            ?? (scope == SystemdScope.System ? "root" : userName);

        if (details is { ExecMainCode: CldExited }) {
            service.LastExitStatus = details.ExecMainStatus;
        }
        else if (details is { ExecMainCode: CldKilled or CldDumped }) {
            service.LastSignal = details.ExecMainStatus;
        }

        return service;
    }

    // Describes the units in batches, keeping what each batch gives. systemctl show prints one block
    // per unit asked for, in order, even for a unit it can't find.
    private static void Describe(
        IReadOnlyList<string>                 names,
        Dictionary<string, LoadedUnit>        loaded,
        SystemdScanCache.ScopeState           state,
        string[]                              scopeArguments,
        Func<IReadOnlyList<string>, string?>  systemctl)
    {
        foreach (string[] batch in names.Chunk(ShowBatchSize)) {
            string? output = systemctl([.. scopeArguments, "show", "--no-pager", $"--property={ShowProperties}", .. batch]);

            if (output is null) {
                continue;
            }

            List<UnitDetails> blocks = ParseShow(output);

            Dictionary<string, UnitDetails> byName = blocks.Count == batch.Length
                ? batch.Zip(blocks).ToDictionary(pair => pair.First, pair => pair.Second, StringComparer.Ordinal)
                : blocks.DistinctBy(block => block.Name).ToDictionary(block => block.Name, StringComparer.Ordinal);

            foreach (string name in batch) {
                if (byName.TryGetValue(name, out UnitDetails? details)) {
                    LoadedUnit? unit = loaded.GetValueOrDefault(name);

                    state.Details[name] = new SystemdScanCache.CachedDetails(unit?.Active ?? "inactive", unit?.Sub ?? "dead", details);
                }
            }
        }
    }

    internal static List<SystemdServiceInfo> GetServices(SystemdScanCache cache, bool refresh, List<string> notes)
    {
        if (!Directory.Exists(BootedMarker)) {
            notes.Add($"systemd NOT FOUND, {BootedMarker} is missing: the machine wasn't booted with systemd");
            return [];
        }

        if (ExternalCommand.Find(systemctlPaths) is not { } systemctl) {
            notes.Add("systemctl NOT FOUND");
            return [];
        }

        TargetUser user = cache.TargetUser ??= TargetUser.Current();

        notes.Add(user.Describe());

        List<SystemdServiceInfo> services = [];

        foreach (SystemdScope scope in (SystemdScope[])[SystemdScope.System, SystemdScope.User]) {
            services.AddRange(ScanScope(
                scope,
                cache.For(scope),
                refresh,
                ScopeArguments(
                    scope,
                    user.IsRoot,
                    user.IsSessionOwner,
                    user.Name),
                arguments => ExternalCommand.Run(systemctl, arguments, ShowTimeoutMs),
                ProcessExists,
                user.Name,
                notes));
        }

        return services;
    }

    // Whether what's cached for a unit still holds: its state hasn't changed, and its main process
    // hasn't been replaced, as a restart between two polls replaces it.
    private static bool IsCurrent(SystemdScanCache.CachedDetails? cached, LoadedUnit? unit, Func<int, bool> processExists) =>
        cached is not null
        && cached.Active == (unit?.Active ?? "inactive")
        && cached.Sub == (unit?.Sub ?? "dead")
        && (cached.Details.MainPid <= 0 || processExists(cached.Details.MainPid));

    // A unit list-units names because something refers to it, though it has no unit file.
    private static bool IsGhost(LoadedUnit unit) => unit is { Load: "not-found", Active: "inactive" };

    // Templates such as getty@.service can't run themselves; their instances are listed instead.
    // An alias names a unit that's listed under its own name.
    private static bool IsListed(KeyValuePair<string, string> unitFile) =>
        !unitFile.Key.EndsWith(TemplateSuffix, StringComparison.Ordinal) && unitFile.Value != "alias";

    private static string? NonEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    // ExecStart is "{ path=/usr/sbin/sshd ; argv[]=/usr/sbin/sshd -D ; ignore_errors=no ; ... }".
    internal static string? ParseCommand(string? execStart)
    {
        const string ArgvField = "argv[]=";

        int start = execStart?.IndexOf(ArgvField, StringComparison.Ordinal) ?? -1;

        if (start < 0) {
            return null;
        }

        start += ArgvField.Length;

        int end = execStart!.IndexOf(" ; ", start, StringComparison.Ordinal);

        return NonEmpty(end < 0 ? execStart[start..].TrimEnd(' ', '}') : execStart[start..end]);
    }

    // Each blank-line-separated block is one unit's "Key=value" lines. A service with several
    // ExecStart commands lists each; the first is kept.
    internal static List<UnitDetails> ParseShow(string output)
    {
        List<UnitDetails> units = [];

        foreach (string block in output.Replace("\r\n", "\n").Split("\n\n", StringSplitOptions.RemoveEmptyEntries)) {
            Dictionary<string, string> properties = new(StringComparer.Ordinal);

            foreach (string line in block.Split('\n')) {
                int equals = line.IndexOf('=');

                if (equals > 0) {
                    properties.TryAdd(line[..equals], line[(equals + 1)..]);
                }
            }

            if (properties.GetValueOrDefault("Id") is not { Length: > 0 } id) {
                continue;
            }

            units.Add(new UnitDetails(
                Name:           id,
                Description:    properties.GetValueOrDefault("Description"),
                LoadState:      properties.GetValueOrDefault("LoadState") ?? string.Empty,
                ActiveState:    properties.GetValueOrDefault("ActiveState") ?? string.Empty,
                SubState:       properties.GetValueOrDefault("SubState") ?? string.Empty,
                UnitFileState:  properties.GetValueOrDefault("UnitFileState"),
                MainPid:        int.TryParse(properties.GetValueOrDefault("MainPID"), out int pid) ? pid : 0,
                FragmentPath:   properties.GetValueOrDefault("FragmentPath"),
                Command:        ParseCommand(properties.GetValueOrDefault("ExecStart")),
                User:           properties.GetValueOrDefault("User"),
                DynamicUser:    properties.GetValueOrDefault("DynamicUser") == "yes",
                Type:           properties.GetValueOrDefault("Type"),
                ExecMainCode:   int.TryParse(properties.GetValueOrDefault("ExecMainCode"), out int code) ? code : 0,
                ExecMainStatus: int.TryParse(properties.GetValueOrDefault("ExecMainStatus"), out int status) ? status : 0));
        }

        return units;
    }

    // Each line is "unit-file state [preset]"; systemd before 245 has no preset column.
    internal static Dictionary<string, string> ParseUnitFiles(string? output)
    {
        Dictionary<string, string> unitFiles = new(StringComparer.Ordinal);

        foreach (string line in (output ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries)) {
            string[] fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            if (fields.Length >= 2) {
                unitFiles.TryAdd(fields[0], fields[1]);
            }
        }

        return unitFiles;
    }

    // Each line is "unit load active sub description", the description taking the rest of the line.
    internal static List<LoadedUnit> ParseUnits(string? output)
    {
        List<LoadedUnit> units = [];

        foreach (string line in (output ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries)) {
            string[] fields = line.Split(' ', 5, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            if (fields.Length >= 4) {
                units.Add(new LoadedUnit(
                    fields[0],
                    fields[1],
                    fields[2],
                    fields[3],
                    fields.Length > 4 ? fields[4] : string.Empty));
            }
        }

        return units;
    }

    private static bool ProcessExists(int pid) => Directory.Exists($"/proc/{pid}");

    internal static List<SystemdServiceInfo> ScanScope(
        SystemdScope                         scope,
        SystemdScanCache.ScopeState          state,
        bool                                 refresh,
        string[]                             scopeArguments,
        Func<IReadOnlyList<string>, string?> systemctl,
        Func<int, bool>                      processExists,
        string?                              userName,
        List<string>                         notes)
    {
        string scopeName = scope == SystemdScope.System ? "system" : "user";

        if (systemctl([.. scopeArguments, "list-units", "--all", .. listOptions]) is not { } units) {
            notes.Add($"{scopeName} services FAILED, systemctl list-units didn't run");
            return [];
        }

        // The manager's units were last loaded at this time; a reload changes it.
        string? stamp    = NonEmpty(systemctl([.. scopeArguments, "show", "--no-pager", "--property=UnitsLoadTimestampMonotonic", "--value"])?.Trim());
        bool    reloaded = stamp is not null && state.LoadStamp is not null && stamp != state.LoadStamp;
        bool    backstop = stamp is null && ++state.PollsSinceUnitFiles >= UnitFilesEveryPolls;

        state.LoadStamp = stamp;

        if (refresh || reloaded || backstop || state.UnitFiles is null) {
            state.UnitFiles           = ParseUnitFiles(systemctl([.. scopeArguments, "list-unit-files", .. listOptions]));
            state.PollsSinceUnitFiles = 0;

            if (refresh || reloaded) {
                state.Details.Clear();
            }
        }

        Dictionary<string, LoadedUnit> loaded = ParseUnits(units)
            .Where(unit => !IsGhost(unit))
            .DistinctBy(unit => unit.Name)
            .ToDictionary(unit => unit.Name, StringComparer.Ordinal);

        SortedSet<string> names = new(StringComparer.Ordinal);

        names.UnionWith(loaded.Keys);
        names.UnionWith(state.UnitFiles.Where(IsListed).Select(unitFile => unitFile.Key));

        List<string> stale = [.. names.Where(name =>
            !IsCurrent(state.Details.GetValueOrDefault(name), loaded.GetValueOrDefault(name), processExists))];

        Describe(
            stale,
            loaded,
            state,
            scopeArguments,
            systemctl);

        foreach (string name in state.Details.Keys.Where(name => !names.Contains(name)).ToList()) {
            state.Details.Remove(name);
        }

        List<SystemdServiceInfo> services = [.. names.Select(name => BuildService(
            scope,
            name,
            loaded.GetValueOrDefault(name),
            state.UnitFiles.GetValueOrDefault(name),
            state.Details.GetValueOrDefault(name)?.Details,
            userName))];

        notes.Add(
            $"{scopeName} services OK, {services.Count} listed: {loaded.Count} loaded, " +
            $"{state.UnitFiles.Count(IsListed)} unit files, {stale.Count(state.Details.ContainsKey)} of {stale.Count} described");

        return services;
    }

    // The system manager needs no option. Under sudo or pkexec the target user's own manager is
    // reached through the machine option (systemd 248 or later), as root has no session bus of the
    // user's to find it by.
    internal static string[] ScopeArguments(
        SystemdScope scope,
        bool         isRoot,
        bool         isSessionOwner,
        string?      userName)
    {
        if (scope == SystemdScope.System) {
            return [];
        }

        return isRoot && !isSessionOwner && userName is not null ? ["--user", $"--machine={userName}@.host"] : ["--user"];
    }

    // A unit file's state: enabled ones (and the units generators make, such as the XDG autostart
    // ones) start with the system or the user's login, disabled ones only when started, static,
    // indirect and transient ones when another unit or a trigger needs them, and masked ones never.
    internal static SystemdStartType ToStartType(string? unitFileState) => unitFileState switch {
        "enabled" or "enabled-runtime" or "linked" or "linked-runtime" or "generated" => SystemdStartType.Automatic,
        "disabled"                                                                    => SystemdStartType.Manual,
        "static" or "indirect" or "transient"                                         => SystemdStartType.OnDemand,
        "masked" or "masked-runtime"                                                  => SystemdStartType.Disabled,
                                                                                    _ => SystemdStartType.Unknown
    };

    // An active one-shot unit whose process has finished is "active (exited)".
    internal static SystemdServiceStatus ToStatus(string activeState, string subState) => activeState switch {
        "active" or "reloading" or "refreshing" => subState == "exited" ? SystemdServiceStatus.Exited : SystemdServiceStatus.Running,
        "activating"                            => SystemdServiceStatus.StartPending,
        "deactivating"                          => SystemdServiceStatus.StopPending,
        "inactive" or "maintenance"             => SystemdServiceStatus.Stopped,
        "failed"                                => SystemdServiceStatus.Failed,
                                              _ => SystemdServiceStatus.Unknown
    };
}
#endif
