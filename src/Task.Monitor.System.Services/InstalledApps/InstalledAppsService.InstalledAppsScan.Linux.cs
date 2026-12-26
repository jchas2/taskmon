#if __LINUX__
using System.Diagnostics;
using System.Globalization;
using Task.Monitor.System.Services.Common;
using Launcher = global::Task.Monitor.System.Services.InstalledApps.DesktopApplications.Launcher;
using Source = global::Task.Monitor.System.Services.InstalledApps.DesktopApplications.Source;

namespace Task.Monitor.System.Services.InstalledApps;

public partial class InstalledAppsService
{
    private const string AppImageExtension = ".AppImage";
    private const string FlatpakManager    = "Flatpak";

    private readonly DpkgDatabase   dpkg   = new();
    private readonly PacmanDatabase pacman = new();
    private readonly RpmDatabase    rpm    = new();

    private HashSet<string> loggedNotes = new(StringComparer.Ordinal);

    internal InstalledApp BuildApp(
        Launcher              launcher,
        PackageOwner?         owner,
        IReadOnlyList<string> locales,
        string?               searchPath)
    {
        DesktopEntry entry   = launcher.Entry;
        string?      program = DesktopEntry.ResolveProgram(DesktopEntry.ProgramOf(entry.Get("Exec")), searchPath);

        string?   version     = owner?.Version;
        DateTime? installDate = owner?.InstallDate;
        long?     sizeKb      = owner?.SizeKb;
        bool      sizePending = false;

        if (owner is { Manager: FlatpakManager, Location: { } deployment }) {
            sizePending = !sizeCache.TryGetCached(deployment, out sizeKb);
        }
        else if (owner is null && program?.EndsWith(AppImageExtension, StringComparison.OrdinalIgnoreCase) == true) {
            FileInfo image = new(program);

            version     = entry.Get("X-AppImage-Version");
            installDate = image.LastWriteTime;
            sizeKb      = PackageOwner.KbFromBytes(image.Length);
        }

        return new InstalledApp {
            Name             = (entry.GetLocalized("Name", locales) ?? entry.Id).Trim(),
            Version          = version,
            Publisher        = owner?.Publisher,
            InstallDate      = installDate,
            InstallLocation  = owner?.Location ?? program,
            EstimatedSizeKb  = sizeKb,
            SizePending      = sizePending,
            UninstallCommand = owner?.UninstallCommand,
            Scope            = owner?.Scope ?? launcher.Folder.Scope,
            Origin           = entry.Path,
            Package          = owner is null ? null : $"{owner.Name} ({owner.Manager})"
        };
    }

    private List<PackageOwner?> FindOwners(List<Launcher> launchers, List<string> notes)
    {
        List<string> packagePaths = launchers
            .Where(launcher => launcher.Folder.Source == Source.Package)
            .SelectMany(launcher => launcher.Paths)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        Dictionary<string, PackageOwner> byPath = dpkg.FindOwners(packagePaths, notes);

        foreach ((string path, PackageOwner owner) in rpm.FindOwners(packagePaths.Where(path => !byPath.ContainsKey(path)).ToList(), notes)) {
            byPath.TryAdd(path, owner);
        }

        foreach ((string path, PackageOwner owner) in pacman.FindOwners(packagePaths.Where(path => !byPath.ContainsKey(path)), notes)) {
            byPath.TryAdd(path, owner);
        }

        Dictionary<string, PackageOwner>? snaps = null;

        if (launchers.Exists(launcher => launcher.Folder.Source == Source.Snap)) {
            snaps = SnapdClient.GetSnaps(out string? error);
            notes.Add(snaps is null ? $"snapd NOT AVAILABLE: {error}" : $"snapd: {snaps.Count} snaps");
        }

        return [.. launchers.Select(launcher => launcher.Folder.Source switch {
            Source.Package => launcher.Paths.Select(path => byPath.GetValueOrDefault(path)).FirstOrDefault(owner => owner is not null),
            Source.Snap    => SnapOwner(launcher, snaps),
                         _ => FlatpakOwner(launcher)
        })];
    }

    private static PackageOwner FlatpakOwner(Launcher launcher)
    {
        string appId = launcher.Entry.Get("X-Flatpak") ?? Path.GetFileNameWithoutExtension(launcher.Entry.Id);

        return FlatpakInstallation.Find(launcher.Folder.FlatpakRoot!, appId, launcher.Folder.Scope) ??
            new PackageOwner(
                Name:             appId,
                Manager:          FlatpakManager,
                Version:          null,
                Publisher:        null,
                InstallDate:      null,
                SizeKb:           null,
                UninstallCommand: $"flatpak uninstall {appId}",
                Scope:            launcher.Folder.Scope);
    }

    private void LogNewNotes(List<string> notes)
    {
        foreach (string note in notes.Where(note => !loggedNotes.Contains(note))) {
            Trace.WriteLine($"{ServiceName}: {note}");
        }

        loggedNotes = notes.ToHashSet(StringComparer.Ordinal);
    }

    private partial InstalledAppsSpecs ScanInstalledApps()
    {
        TargetUser   user       = TargetUser.Current();
        string?      searchPath = Environment.GetEnvironmentVariable("PATH");
        List<string> notes      = [];

        // XDG_DATA_HOME is the target user's own only in their session; sudo's environment is root's.
        List<DesktopApplications.Folder> folders = DesktopApplications.Folders(
            user.HomeDirectory,
            user.IsSessionOwner ? Environment.GetEnvironmentVariable("XDG_DATA_HOME") : null,
            Environment.GetEnvironmentVariable("XDG_DATA_DIRS"));

        List<Launcher>        launchers = DesktopApplications.Find(folders, searchPath);
        List<PackageOwner?>   owners    = FindOwners(launchers, notes);
        IReadOnlyList<string> locales   = DesktopEntry.LocalesOf(CultureInfo.CurrentUICulture);

        InstalledAppsSpecs specs = new() {
            Apps = [.. launchers.Select((launcher, i) => BuildApp(
                launcher,
                owners[i],
                locales,
                searchPath))]
        };

        specs.Apps.Sort(static (left, right) =>
            string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase));

        IEnumerable<string> byManager = owners
            .GroupBy(owner => owner?.Manager ?? "no package")
            .OrderBy(group => group.Key, StringComparer.Ordinal)
            .Select(group => $"{group.Count()} {group.Key}");

        notes.Add($"{specs.Apps.Count} apps from {folders.Count} folders: {string.Join(", ", byManager)}");
        LogNewNotes(notes);

        return specs;
    }

    private static PackageOwner SnapOwner(Launcher launcher, Dictionary<string, PackageOwner>? snaps)
    {
        string instance = launcher.Entry.Get("X-SnapInstanceName") ?? launcher.Entry.Id.Split('_')[0];

        return snaps?.GetValueOrDefault(instance) ??
            new PackageOwner(
                Name:             instance,
                Manager:          "snap",
                Version:          null,
                Publisher:        null,
                InstallDate:      null,
                SizeKb:           null,
                UninstallCommand: $"snap remove {instance}",
                Location:         $"/snap/{instance}/current");
    }
}
#endif
