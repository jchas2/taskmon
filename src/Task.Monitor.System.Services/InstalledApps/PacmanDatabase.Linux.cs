#if __LINUX__
using System.Diagnostics;
using System.Globalization;

namespace Task.Monitor.System.Services.InstalledApps;

// Arch's package database: a folder per installed package under /var/lib/pacman/local.
internal sealed class PacmanDatabase(string localFolder = PacmanDatabase.LocalFolder)
{
    internal const string LocalFolder = "/var/lib/pacman/local";

    private const string UnknownPackager = "Unknown Packager";

    private Dictionary<string, PackageOwner> owners = new(StringComparer.Ordinal);
    private DateTime                         stamp;

    public Dictionary<string, PackageOwner> FindOwners(IEnumerable<string> paths, List<string> notes)
    {
        Refresh(notes);

        Dictionary<string, PackageOwner> found = new(StringComparer.Ordinal);

        foreach (string path in paths) {
            if (owners.TryGetValue(path, out PackageOwner? owner)) {
                found[path] = owner;
            }
        }

        return found;
    }

    private static string? First(Dictionary<string, List<string>> sections, string name) =>
        sections.TryGetValue(name, out List<string>? values) && values.Count > 0 ? values[0] : null;

    internal static Dictionary<string, List<string>> ParseSections(string text)
    {
        Dictionary<string, List<string>> sections = new(StringComparer.Ordinal);
        List<string>?                    current  = null;

        // A pacman database file is a list of %SECTION% headers, each followed by its values
        // and a blank line.
        foreach (string rawLine in text.Split('\n')) {
            string line = rawLine.TrimEnd('\r');

            if (line.Length > 2 && line[0] == '%' && line[^1] == '%') {
                current = [];
                sections.TryAdd(line[1..^1], current);
            }
            else if (line.Length == 0) {
                current = null;
            }
            else {
                current?.Add(line);
            }
        }

        return sections;
    }

    private void Refresh(List<string> notes)
    {
        DirectoryInfo local = new(localFolder);

        if (!local.Exists) {
            owners = new Dictionary<string, PackageOwner>(StringComparer.Ordinal);
            return;
        }

        if (local.LastWriteTimeUtc == stamp) {
            return;
        }

        Stopwatch                        elapsed  = Stopwatch.StartNew();
        Dictionary<string, PackageOwner> index    = new(StringComparer.Ordinal);
        int                              packages = 0;

        try {
            foreach (DirectoryInfo package in local.EnumerateDirectories()) {
                string filesPath = Path.Combine(package.FullName, "files");

                if (!File.Exists(filesPath)) {
                    continue;
                }

                packages++;

                // Paths in a files list have no leading slash.
                List<string> launchers = ParseSections(File.ReadAllText(filesPath)).GetValueOrDefault("FILES", [])
                    .Select(file => "/" + file)
                    .Where(file => file.EndsWith(".desktop", StringComparison.Ordinal) && file.Contains("/applications/", StringComparison.Ordinal))
                    .ToList();

                if (launchers.Count == 0 || ToOwner(ParseSections(File.ReadAllText(Path.Combine(package.FullName, "desc")))) is not { } owner) {
                    continue;
                }

                foreach (string launcher in launchers) {
                    index.TryAdd(launcher, owner);
                }
            }

            owners = index;
            stamp  = local.LastWriteTimeUtc;
            notes.Add($"pacman: {packages} packages, {owners.Count} launchers indexed in {elapsed.ElapsedMilliseconds} ms");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            notes.Add($"pacman FAILED: {ex.Message}");
        }
    }

    internal static PackageOwner? ToOwner(Dictionary<string, List<string>> desc)
    {
        if (First(desc, "NAME") is not { } name) {
            return null;
        }

        string? packager = First(desc, "PACKAGER");

        return new PackageOwner(
            Name:             name,
            Manager:          "pacman",
            Version:          PackageOwner.WithoutEpoch(First(desc, "VERSION")),
            Publisher:        packager == UnknownPackager ? null : PackageOwner.WithoutEmail(packager),
            InstallDate:      long.TryParse(
                First(desc, "INSTALLDATE"),
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out long seconds) ? DateTimeOffset.FromUnixTimeSeconds(seconds).LocalDateTime : null,
            SizeKb:           PackageOwner.KbFromBytes(long.TryParse(
                First(desc, "SIZE"),
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out long bytes) ? bytes : null),
            UninstallCommand: $"pacman -R {name}");
    }
}
#endif
