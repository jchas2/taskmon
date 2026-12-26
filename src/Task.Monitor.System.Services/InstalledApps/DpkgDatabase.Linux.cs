#if __LINUX__
using System.Diagnostics;
using System.Globalization;

namespace Task.Monitor.System.Services.InstalledApps;

// Debian's package database: /var/lib/dpkg/status describes each package, and info/<package>.list
// lists its files.
internal sealed class DpkgDatabase(string statusPath = DpkgDatabase.StatusPath, string infoFolder = DpkgDatabase.InfoFolder)
{
    internal const string InfoFolder = "/var/lib/dpkg/info";
    internal const string StatusPath = "/var/lib/dpkg/status";

    private const string ListExtension = ".list";

    private Dictionary<string, PackageOwner> owners = new(StringComparer.Ordinal);
    private (DateTime Written, long Length)  stamp;

    internal sealed record Package(
        string Name,
        string Architecture,
        string Version,
        string Maintainer,
        long?  InstalledSizeKb);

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

    private Dictionary<string, PackageOwner> Index(List<Package> packages, out int packageCount)
    {
        Dictionary<string, Package> byListName = new(StringComparer.Ordinal);

        // A Multi-Arch: same package's list is named <package>:<architecture>.list, any other's <package>.list.
        foreach (Package package in packages) {
            byListName.TryAdd($"{package.Name}:{package.Architecture}", package);
            byListName.TryAdd(package.Name, package);
        }

        packageCount = packages.Count;

        Dictionary<string, PackageOwner> index = new(StringComparer.Ordinal);

        foreach (string list in Directory.EnumerateFiles(infoFolder, "*" + ListExtension)) {
            string listName = Path.GetFileNameWithoutExtension(list);

            if (!byListName.TryGetValue(listName, out Package? package)) {
                continue;
            }

            PackageOwner? owner = null;

            foreach (string launcher in LaunchersIn(ReadLines(list))) {
                owner ??= ToOwner(package, File.GetLastWriteTime(list));
                index.TryAdd(launcher, owner);
            }
        }

        return index;
    }

    internal static IEnumerable<string> LaunchersIn(IEnumerable<string> listLines) =>
        listLines.Where(line => line.EndsWith(".desktop", StringComparison.Ordinal) && line.Contains("/applications/", StringComparison.Ordinal));

    internal static List<Package> ParseStatus(string text)
    {
        List<Package>              packages = [];
        Dictionary<string, string> fields   = new(StringComparer.Ordinal);

        foreach (string line in text.Split('\n').Append(string.Empty)) {
            if (line.Length == 0) {
                if (fields.GetValueOrDefault("Package") is { Length: > 0 } name &&
                    fields.GetValueOrDefault("Status")?.EndsWith(" installed", StringComparison.Ordinal) == true) {

                    packages.Add(new Package(
                        name,
                        fields.GetValueOrDefault("Architecture") ?? string.Empty,
                        fields.GetValueOrDefault("Version") ?? string.Empty,
                        fields.GetValueOrDefault("Maintainer") ?? string.Empty,
                        long.TryParse(
                            fields.GetValueOrDefault("Installed-Size"),
                            NumberStyles.None,
                            CultureInfo.InvariantCulture,
                            out long size) ? size : null));
                }

                fields.Clear();
                continue;
            }

            int colon = line.IndexOf(':');

            if (line[0] is not (' ' or '\t') && colon > 0) {
                fields.TryAdd(line[..colon], line[(colon + 1)..].Trim());
            }
        }

        return packages;
    }

    private static IEnumerable<string> ReadLines(string path)
    {
        try {
            return File.ReadAllLines(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            return [];
        }
    }

    private void Refresh(List<string> notes)
    {
        FileInfo status = new(statusPath);

        if (!status.Exists) {
            owners = new Dictionary<string, PackageOwner>(StringComparer.Ordinal);
            return;
        }

        (DateTime Written, long Length) current = (status.LastWriteTimeUtc, status.Length);

        if (current == stamp) {
            return;
        }

        Stopwatch elapsed = Stopwatch.StartNew();

        try {
            owners = Index(ParseStatus(File.ReadAllText(statusPath)), out int packageCount);
            stamp  = current;
            notes.Add($"dpkg: {packageCount} packages, {owners.Count} launchers indexed in {elapsed.ElapsedMilliseconds} ms");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            notes.Add($"dpkg FAILED: {ex.Message}");
        }
    }

    private static PackageOwner ToOwner(Package package, DateTime listWritten) =>
        new(
            Name:             package.Name,
            Manager:          "dpkg",
            Version:          PackageOwner.WithoutEpoch(package.Version),
            Publisher:        PackageOwner.WithoutEmail(package.Maintainer),
            InstallDate:      listWritten,
            SizeKb:           package.InstalledSizeKb,
            UninstallCommand: $"apt remove {package.Name}");
}
#endif
