#if __LINUX__
using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.Startup;

// The XDG Autostart Specification's entries.
internal static class XdgAutostart
{
    internal const string FolderName = "autostart";

    private const string DefaultConfigFolder = "/etc/xdg";
    private const string EntryGroup          = "[Desktop Entry]";
    private const string GnomeDesktop        = "GNOME";
    private const string GnomeEnabledKey     = "X-GNOME-Autostart-enabled";
    private const string HiddenKey           = "Hidden";

    // A user file that only turns the system entry of the same name off.
    internal const string TurnOffFile = EntryGroup + "\n" + HiddenKey + "=true\n";

    internal sealed record Entry(
        string       Id,
        DesktopEntry Description,
        string?      UserFile,
        string?      SystemFile,
        bool         TurnedOff);

    internal sealed record Folder(string Path, StartupEntryScope Scope);

    // The session the entries start in. Desktops are XDG_CURRENT_DESKTOP's names, such as ubuntu and
    // GNOME, and none when it isn't known.
    internal sealed record Session(
        IReadOnlyList<string> Desktops,
        bool                  UnderSystemd,
        string?               SearchPath);

    private static string EditEntryGroup(string text, Func<string, string, bool> drop, string? insert)
    {
        List<string> lines    = [];
        bool         inEntry  = false;
        bool         inserted = false;

        foreach (string line in text.Split('\n')) {
            string trimmed = line.Trim();

            if (trimmed.StartsWith('[')) {
                inEntry = trimmed == EntryGroup;
                lines.Add(line);

                if (inEntry && insert is not null && !inserted) {
                    lines.Add(insert);
                    inserted = true;
                }

                continue;
            }

            int equals = trimmed.IndexOf('=');

            if (inEntry && equals > 0 && !trimmed.StartsWith('#') && drop(trimmed[..equals].TrimEnd(), trimmed[(equals + 1)..].Trim())) {
                continue;
            }

            lines.Add(line);
        }

        if (insert is not null && !inserted) {
            lines.InsertRange(0, [EntryGroup, insert]);
        }

        return string.Join('\n', lines);
    }

    private static List<string> EnumerateEntries(string folder)
    {
        try {
            return Directory.Exists(folder)
                ? [.. Directory.EnumerateFiles(folder, "*.desktop").Order(StringComparer.Ordinal)]
                : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            return [];
        }
    }

    internal static List<Entry> Find(IReadOnlyList<Folder> folders, Session session)
    {
        SortedDictionary<string, List<(DesktopEntry File, Folder Folder)>> byId = new(StringComparer.Ordinal);

        foreach (Folder folder in folders) {
            foreach (string path in EnumerateEntries(folder.Path)) {
                string id = Path.GetFileName(path);

                if (Read(id, path) is not { } file) {
                    continue;
                }

                if (!byId.TryGetValue(id, out List<(DesktopEntry File, Folder Folder)>? files)) {
                    byId[id] = files = [];
                }

                files.Add((file, folder));
            }
        }

        List<Entry> entries = [];

        foreach ((string id, List<(DesktopEntry File, Folder Folder)> files) in byId) {
            DesktopEntry? description = files.Select(found => found.File).FirstOrDefault(HasCommand);

            if (description is null || !IsStarted(description, session)) {
                continue;
            }

            entries.Add(new Entry(
                id,
                description,
                files[0].Folder.Scope == StartupEntryScope.User ? files[0].File.Path : null,
                files.FirstOrDefault(found => found.Folder.Scope == StartupEntryScope.Machine).File?.Path,
                IsTurnedOff(files[0].File, session.Desktops)));
        }

        return entries;
    }

    internal static List<Folder> Folders(
        string  home,
        string? configHome,
        string? configDirs)
    {
        // The user's folder, from XDG_CONFIG_HOME or ~/.config. 
        string userFolder = Path.Combine(
            Path.IsPathRooted(configHome) ? configHome : Path.Combine(home, ".config"),
            FolderName);

        // Then the system's, from XDG_CONFIG_DIRS or /etc/xdg.
        List<string> systemFolders = [.. (configDirs ?? string.Empty)
            .Split(':', StringSplitOptions.RemoveEmptyEntries)
            .Where(Path.IsPathRooted)];

        if (systemFolders.Count == 0) {
            systemFolders.Add(DefaultConfigFolder);
        }

        List<Folder>    folders = [new Folder(userFolder, StartupEntryScope.User)];
        HashSet<string> seen    = new(StringComparer.Ordinal) { userFolder };

        foreach (string systemFolder in systemFolders) {
            string folder = Path.Combine(Path.TrimEndingDirectorySeparator(systemFolder), FolderName);

            if (seen.Add(folder)) {
                folders.Add(new Folder(folder, StartupEntryScope.Machine));
            }
        }

        return folders;
    }

    private static bool HasCommand(DesktopEntry file) => !string.IsNullOrWhiteSpace(file.Get("Exec"));

    // Whether a file has no keys left (the Hidden key has been removed).
    internal static bool IsEmpty(string text) =>
        text.Split('\n')
            .Select(line => line.Trim())
            .All(line => line.Length == 0 || line[0] is '#' or '[');

    private static bool IsFalse(string? value) => value is "false" or "0";

    internal static bool IsForDesktop(DesktopEntry entry, IReadOnlyList<string> desktops)
    {
        string[]? onlyShowIn = ListOf(entry.Get("OnlyShowIn"));
        string[]  notShowIn  = ListOf(entry.Get("NotShowIn")) ?? [];

        if (desktops.Count == 0) {
            return true;
        }

        foreach (string desktop in desktops) {
            if (onlyShowIn?.Contains(desktop, StringComparer.Ordinal) == true) {
                return true;
            }

            if (notShowIn.Contains(desktop, StringComparer.Ordinal)) {
                return false;
            }
        }

        return onlyShowIn is null;
    }

    internal static bool IsStarted(DesktopEntry entry, Session session)
    {
        // The following rules handle gnome-session and the systemd autostart generator, 
        // other desktops are not handled. 
        if (entry.Get("Type") is { } type && type != "Application") {
            return false;
        }

        if (entry.Get("TryExec") is { Length: > 0 } tryExec && DesktopEntry.ResolveProgram(tryExec, session.SearchPath) is null) {
            return false;
        }

        if (session.UnderSystemd && (entry.GetBoolean("X-systemd-skip") || entry.GetBoolean("X-GNOME-HiddenUnderSystemd"))) {
            return false;
        }

        if (session.Desktops.Contains(GnomeDesktop, StringComparer.Ordinal) && !string.IsNullOrWhiteSpace(entry.Get("X-GNOME-Autostart-Phase"))) {
            return false;
        }

        return IsForDesktop(entry, session.Desktops);
    }

    // Hidden=true turns an entry off everywhere. X-GNOME-Autostart-enabled=false, 
    // turns it off only for gnome-session; the systemd generator ignores it.
    internal static bool IsTurnedOff(DesktopEntry file, IReadOnlyList<string> desktops) =>
        file.GetBoolean(HiddenKey) || (desktops.Contains(GnomeDesktop, StringComparer.Ordinal) && IsFalse(file.Get(GnomeEnabledKey)));

    // Returns true if a file's own keys turn the entry off.
    internal static bool IsTurnedOff(string text) =>
        DesktopEntry.Parse(string.Empty, string.Empty, text) is { } file && (file.GetBoolean(HiddenKey) || IsFalse(file.Get(GnomeEnabledKey)));

    private static string[]? ListOf(string? value) =>
        value is null ? null : value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static DesktopEntry? Read(string id, string path)
    {
        try {
            return DesktopEntry.Parse(id, path, File.ReadAllText(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            return null;
        }
    }

    internal static string WithHidden(string text) =>
        EditEntryGroup(text, (key, _) => key == HiddenKey, $"{HiddenKey}=true");

    internal static string WithoutTurnOff(string text) =>
        EditEntryGroup(text, (key, value) => key == HiddenKey || (key == GnomeEnabledKey && IsFalse(value)), insert: null);
}
#endif
