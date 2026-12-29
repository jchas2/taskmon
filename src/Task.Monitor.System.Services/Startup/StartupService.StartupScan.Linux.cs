#if __LINUX__
using System.Globalization;
using Task.Monitor.System.Services.Common;
using Task.Monitor.System.Services.InstalledApps;
using Task.Monitor.System.Services.SystemdServices;

namespace Task.Monitor.System.Services.Startup;

public partial class StartupService
{
    private const string SnapUnitPrefix = "snap.";

    private readonly PackageDatabases    packages     = new(PackagedFiles.StartupFiles);
    private readonly SystemdStartupUnits systemdUnits = new();

    private static string? AutostartPublisher(
        XdgAutostart.Entry               entry,
        Dictionary<string, PackageOwner> owners,
        string                           home)
    {
        // Flatpak apps write a user file when login is initiated.
        if (entry.Description.Get("X-Flatpak") is { Length: > 0 } appId) {
            return (FlatpakInstallation.Find(Path.Combine(
                home,
                ".local",
                "share",
                "flatpak"), appId, InstalledAppScope.User)
                ?? FlatpakInstallation.Find(DesktopApplications.FlatpakSystemRoot, appId, InstalledAppScope.Machine))?.Publisher;
        }

        return entry.SystemFile is { } systemFile
            ? owners.GetValueOrDefault(systemFile)?.Publisher
            : null;
    }

    internal static StartupEntry BuildAutostartEntry(
        XdgAutostart.Entry    entry,
        string                userFolder,
        IReadOnlyList<string> locales,
        string?               searchPath,
        string?               publisher)
    {
        string  exec    = entry.Description.Get("Exec") ?? string.Empty;
        string? program = DesktopEntry.ProgramOf(exec);

        return new StartupEntry {
            Name           = NonEmpty(entry.Description.GetLocalized("Name", locales))?.Trim() ?? Path.GetFileNameWithoutExtension(entry.Id),
            Command        = exec,
            ExecutablePath = DesktopEntry.ResolveProgram(program, searchPath) ?? program,
            Publisher      = publisher,
            Source         = StartupEntrySource.Autostart,
            Scope          = entry.SystemFile is null ? StartupEntryScope.User : StartupEntryScope.Machine,
            State          = entry.TurnedOff ? StartupEntryState.Disabled : StartupEntryState.Enabled,
            Origin         = entry.SystemFile ?? entry.Description.Path,
            Autostart      = new AutostartTarget(Path.Combine(userFolder, entry.Id), entry.SystemFile)
        };
    }

    internal static StartupEntry BuildUnitEntry(SystemdStartupUnits.Unit unit, string? publisher) =>
        new() {
            Name           = unit.Name,
            Command        = unit.Command ?? string.Empty,
            ExecutablePath = unit.Command is { } command && command.StartsWith('/') ? command.Split(' ', 2)[0] : null,
            Publisher      = publisher,
            Source         = StartupEntrySource.SystemdUnit,
            Scope          = unit.ForEveryUser ? StartupEntryScope.Machine : StartupEntryScope.User,
            State          = unit.Enabled ? StartupEntryState.Enabled : StartupEntryState.Disabled,
            Origin         = unit.FragmentPath ?? unit.Name,
            Unit           = new SystemdUnitTarget(unit.Name, unit.ForEveryUser)
        };

    private static string? NonEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    internal static Dictionary<string, string> ParseEnvironment(string? output)
    {
        Dictionary<string, string> variables = new(StringComparer.Ordinal);

        foreach (string line in (output ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries)) {
            // systemctl show-environment prints one KEY=value line per variable.
            int equals = line.IndexOf('=');

            if (equals > 0) {
                variables.TryAdd(line[..equals], line[(equals + 1)..].TrimEnd('\r'));
            }
        }

        return variables;
    }

    private partial StartupSpecs ScanStartup()
    {
        StartupSpecs specs      = new();
        TargetUser   user       = TargetUser.Current();
        string?      searchPath = Environment.GetEnvironmentVariable("PATH");
        bool         systemd    = Directory.Exists(SystemdServiceLookup.BootedMarker);
        string?      systemctl  = systemd ? SystemdServiceLookup.FindSystemctl() : null;

        string[] userArguments = SystemdServiceLookup.ScopeArguments(
            SystemdScope.User,
            user.IsRoot,
            user.IsSessionOwner,
            user.Name);

        Func<IReadOnlyList<string>, string?>? run = systemctl is null
            ? null
            : arguments => ExternalCommand.Run(systemctl, arguments);

        scanNotes.Add(user.Describe());

        // The session's settings are in Task Monitor's environment when it runs in the session. Under
        // sudo, or from outside the session such as over SSH, the user's systemd manager has them, as
        // the session hands them on to it.
        string? desktop    = NonEmpty(Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP"));
        string? configHome = user.IsSessionOwner ? Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") : null;
        string? configDirs = user.IsSessionOwner ? Environment.GetEnvironmentVariable("XDG_CONFIG_DIRS") : null;
        string? dataHome   = user.IsSessionOwner ? Environment.GetEnvironmentVariable("XDG_DATA_HOME") : null;

        if ((desktop is null || !user.IsSessionOwner) && run is not null) {
            Dictionary<string, string> session = ParseEnvironment(run([.. userArguments, "show-environment"]));

            desktop    ??= NonEmpty(session.GetValueOrDefault("XDG_CURRENT_DESKTOP"));
            configHome ??= session.GetValueOrDefault("XDG_CONFIG_HOME");
            configDirs ??= session.GetValueOrDefault("XDG_CONFIG_DIRS");
            dataHome   ??= session.GetValueOrDefault("XDG_DATA_HOME");
        }

        string[] desktops = (desktop ?? string.Empty).Split(':', StringSplitOptions.RemoveEmptyEntries);

        scanNotes.Add(desktops.Length > 0
            ? $"desktop {desktop}"
            : "desktop NOT KNOWN, so entries for every desktop are listed");

        List<XdgAutostart.Folder> folders = XdgAutostart.Folders(
            user.HomeDirectory,
            configHome,
            configDirs);

        List<XdgAutostart.Entry> autostart = XdgAutostart.Find(folders, new XdgAutostart.Session(desktops, systemd, searchPath));

        scanNotes.Add($"autostart: {autostart.Count} entries from {folders.Count} folders, {autostart.Count(entry => entry.TurnedOff)} turned off");

        List<SystemdStartupUnits.Unit> units = [];

        if (run is not null) {
            units = systemdUnits.Find(
                userArguments,
                SystemdStartupUnits.UnitFolders(
                    user.HomeDirectory,
                    configHome,
                    dataHome,
                    user.Uid),
                run,
                scanNotes);
        }
        else {
            scanNotes.Add(systemd
                ? "systemctl NOT FOUND, so no systemd units are listed"
                : $"systemd NOT FOUND, {SystemdServiceLookup.BootedMarker} is missing, so no systemd units are listed");
        }

        Dictionary<string, PackageOwner> owners = packages.FindOwners(
            [.. autostart.Select(entry => entry.SystemFile).Concat(units.Select(unit => unit.FragmentPath)).OfType<string>().Distinct(StringComparer.Ordinal)],
            scanNotes);

        Dictionary<string, PackageOwner>? snaps = null;

        if (units.Exists(unit => SnapName(unit.Name) is not null)) {
            snaps = SnapdClient.GetSnaps(out string? error);
            scanNotes.Add(snaps is null ? $"snapd NOT AVAILABLE: {error}" : $"snapd: {snaps.Count} snaps");
        }

        IReadOnlyList<string> locales = DesktopEntry.LocalesOf(CultureInfo.CurrentUICulture);

        specs.Entries.AddRange(autostart.Select(entry => BuildAutostartEntry(
            entry,
            folders[0].Path,
            locales,
            searchPath,
            AutostartPublisher(entry, owners, user.HomeDirectory))));

        specs.Entries.AddRange(units.Select(unit => BuildUnitEntry(unit, UnitPublisher(unit, owners, snaps))));

        return specs;
    }

    internal static string? SnapName(string unit)
    {
        if (!unit.StartsWith(SnapUnitPrefix, StringComparison.Ordinal)) {
            return null;
        }

        // snapd names a snap's units snap.<snap>.<app>.<type>.
        string[] parts = unit.Split('.');

        return parts.Length >= 4 && parts[1].Length > 0 ? parts[1] : null;
    }

    private static string? UnitPublisher(
        SystemdStartupUnits.Unit          unit,
        Dictionary<string, PackageOwner>  owners,
        Dictionary<string, PackageOwner>? snaps)
    {
        if (SnapName(unit.Name) is { } snap) {
            return snaps?.GetValueOrDefault(snap)?.Publisher;
        }

        return unit.FragmentPath is { } path
            ? owners.GetValueOrDefault(path)?.Publisher
            : null;
    }
}
#endif
