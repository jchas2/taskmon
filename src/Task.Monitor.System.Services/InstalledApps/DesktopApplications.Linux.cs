#if __LINUX__
using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.InstalledApps;

internal static class DesktopApplications
{
    internal const string FlatpakSystemRoot = "/var/lib/flatpak";
    internal const string SnapDesktopFolder = "/var/lib/snapd/desktop";

    private const string ApplicationsFolder = "applications";
    private const string DesktopExtension   = ".desktop";

    private static readonly EnumerationOptions launcherSearch = new() {
        RecurseSubdirectories = true,
        IgnoreInaccessible    = true,
        AttributesToSkip      = 0
    };

    private static readonly string[] defaultDataFolders = ["/usr/local/share", "/usr/share"];

    internal enum Source
    {
        Package,
        Snap,
        Flatpak
    }

    internal sealed record Folder(
        string            Path,
        Source            Source,
        InstalledAppScope Scope,
        string?           FlatpakRoot = null);

    internal sealed record Launcher(
        DesktopEntry          Entry,
        Folder                Folder,
        IReadOnlyList<string> Paths);

    private static IEnumerable<string> EnumerateLaunchers(string folder)
    {
        if (!Directory.Exists(folder)) {
            return [];
        }

        try {
            return Directory.EnumerateFiles(folder, "*" + DesktopExtension, launcherSearch).Order(StringComparer.Ordinal).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            return [];
        }
    }

    internal static List<Launcher> Find(IReadOnlyList<Folder> folders, string? searchPath)
    {
        Dictionary<string, (DesktopEntry Entry, Folder Folder, List<string> Paths)> byKey = new(StringComparer.Ordinal);

        foreach (Folder folder in folders) {
            foreach (string path in EnumerateLaunchers(folder.Path)) {
                string id  = Path.GetRelativePath(folder.Path, path).Replace('/', '-');
                string key = (folder.Source == Source.Package ? string.Empty : folder.Path) + "|" + id;

                if (byKey.TryGetValue(key, out (DesktopEntry Entry, Folder Folder, List<string> Paths) found)) {
                    found.Paths.Add(path);
                    continue;
                }

                if (ReadEntry(id, path) is { } entry) {
                    byKey[key] = (entry, folder, [path]);
                }
            }
        }

        return [.. byKey.Values
            .Where(found => IsVisible(found.Entry, searchPath))
            .Select(found => new Launcher(found.Entry, found.Folder, found.Paths))];
    }

    internal static List<Folder> Folders(
        string  home,
        string? dataHome,
        string? dataDirs)
    {
        string userData    = Path.IsPathRooted(dataHome) ? dataHome! : Path.Combine(home, ".local", "share");

        string userFlatpak = Path.Combine(
            home,
            ".local",
            "share",
            "flatpak");

        List<string> dataFolders = (dataDirs ?? string.Empty)
            .Split(':', StringSplitOptions.RemoveEmptyEntries)
            .Where(Path.IsPathRooted)
            .ToList();

        if (dataFolders.Count == 0) {
            dataFolders.AddRange(defaultDataFolders);
        }

        dataFolders.Insert(0, userData);
        dataFolders.AddRange([Path.Combine(userFlatpak, "exports", "share"), Path.Combine(FlatpakSystemRoot, "exports", "share"), SnapDesktopFolder]);

        List<Folder>    folders = [];
        HashSet<string> seen    = new(StringComparer.Ordinal);

        foreach (string dataFolder in dataFolders) {
            string trimmed = Path.TrimEndingDirectorySeparator(dataFolder);

            if (seen.Add(trimmed)) {
                folders.Add(ToFolder(trimmed, home, userFlatpak));
            }
        }

        return folders;
    }

    private static bool IsVisible(DesktopEntry entry, string? searchPath) =>
        entry.Get("Type") == "Application" &&
        !string.IsNullOrWhiteSpace(entry.Get("Name")) &&
        !entry.GetBoolean("NoDisplay") &&
        !entry.GetBoolean("Hidden") &&
        (entry.Get("TryExec") is not { Length: > 0 } tryExec || DesktopEntry.ResolveProgram(tryExec, searchPath) is not null);

    private static DesktopEntry? ReadEntry(string id, string path)
    {
        try {
            return DesktopEntry.Parse(id, path, File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            return null;
        }
    }

    private static Folder ToFolder(
        string dataFolder,
        string home,
        string userFlatpak)
    {
        string applications = Path.Combine(dataFolder, ApplicationsFolder);

        if (dataFolder == Path.Combine(userFlatpak, "exports", "share")) {
            return new Folder(
                applications,
                Source.Flatpak,
                InstalledAppScope.User,
                userFlatpak);
        }

        if (dataFolder == Path.Combine(FlatpakSystemRoot, "exports", "share")) {
            return new Folder(
                applications,
                Source.Flatpak,
                InstalledAppScope.Machine,
                FlatpakSystemRoot);
        }

        if (dataFolder == SnapDesktopFolder) {
            return new Folder(applications, Source.Snap, InstalledAppScope.Machine);
        }

        return new Folder(
            applications,
            Source.Package,
            dataFolder.StartsWith(Path.TrimEndingDirectorySeparator(home) + "/", StringComparison.Ordinal) ? InstalledAppScope.User : InstalledAppScope.Machine);
    }
}
#endif
