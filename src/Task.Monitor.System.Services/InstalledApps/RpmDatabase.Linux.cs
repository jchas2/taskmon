#if __LINUX__
using System.Globalization;
using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.InstalledApps;

// Fedora and openSUSE's package database, asked with one rpm -qf call for all the files.
internal sealed class RpmDatabase
{
    // %{=NAME} repeats a single-valued tag on every line of a [%{FILENAMES}] list.
    internal const string QueryFormat = @"[%{FILENAMES}\t%{=NAME}\t%{=VERSION}-%{=RELEASE}\t%{=VENDOR}\t%{=INSTALLTIME}\t%{=SIZE}\n]";

    private const string NoValue = "(none)";

    private static readonly string[] databaseFolders = ["/usr/lib/sysimage/rpm", "/var/lib/rpm"];
    private static readonly string[] rpmPaths        = ["/usr/bin/rpm", "/bin/rpm"];

    private readonly PackagedFiles                         files;
    private readonly string[]                              folders;
    private readonly Func<IReadOnlyList<string>, string?>? query;

    private Dictionary<string, PackageOwner> owners = new(StringComparer.Ordinal);
    private string?                          ownersKey;

    public RpmDatabase(PackagedFiles files)
        : this(files, null, databaseFolders)
    {
    }

    internal RpmDatabase(PackagedFiles files, Func<IReadOnlyList<string>, string?>? query, string[] folders)
    {
        this.files   = files;
        this.query   = query;
        this.folders = folders;
    }

    private static string? DatabaseStamp(string[] folders)
    {
        foreach (string folder in folders) {
            DirectoryInfo directory = new(folder);

            if (!directory.Exists) {
                continue;
            }

            try {
                // rpm rewrites its database files in place, so their dates change, not the folder's.
                DateTime newest = directory
                    .EnumerateFiles()
                    .Select(file => file.LastWriteTimeUtc)
                    .DefaultIfEmpty(directory.LastWriteTimeUtc).Max();
                
                return $"{folder}:{newest.Ticks}";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                return null;
            }
        }

        return null;
    }

    public Dictionary<string, PackageOwner> FindOwners(IReadOnlyCollection<string> paths, List<string> notes)
    {
        Func<IReadOnlyList<string>, string?>? run = query ?? Runner();

        if (paths.Count == 0 || run is null || DatabaseStamp(folders) is not { } stamp) {
            return new Dictionary<string, PackageOwner>(StringComparer.Ordinal);
        }

        string key = stamp + "|" + string.Join("|", paths.Order(StringComparer.Ordinal));

        if (key != ownersKey) {
            string[] arguments = ["-qf", "--queryformat", QueryFormat, .. paths];
            string?  output    = run(arguments);

            if (output is null) {
                notes.Add("rpm FAILED: rpm -qf didn't run");
                return new Dictionary<string, PackageOwner>(StringComparer.Ordinal);
            }

            owners    = ParseQuery(output, paths.ToHashSet(StringComparer.Ordinal));
            ownersKey = key;
            notes.Add($"rpm: {owners.Count} of {paths.Count} {files.Name} owned");
        }

        return owners;
    }

    internal static Dictionary<string, PackageOwner> ParseQuery(string output, IReadOnlySet<string> paths)
    {
        Dictionary<string, PackageOwner> found = new(StringComparer.Ordinal);

        // Lines for files that weren't asked about, and rpm's "file ... is not owned by any package"
        // messages, are skipped.
        foreach (string line in output.Split('\n')) {
            string[] fields = line.Split('\t');

            if (fields.Length != 6 || !paths.Contains(fields[0]) || found.ContainsKey(fields[0])) {
                continue;
            }

            found[fields[0]] = new PackageOwner(
                Name:             fields[1],
                Manager:          "rpm",
                Version:          fields[2],
                Publisher:        fields[3] == NoValue ? null : fields[3],
                InstallDate:      long.TryParse(
                    fields[4],
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out long seconds) ? DateTimeOffset.FromUnixTimeSeconds(seconds).LocalDateTime : null,
                SizeKb:           PackageOwner.KbFromBytes(long.TryParse(
                    fields[5],
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out long bytes) ? bytes : null),
                UninstallCommand: $"rpm -e {fields[1]}");
        }

        return found;
    }

    private static Func<IReadOnlyList<string>, string?>? Runner() =>
        ExternalCommand.Find(rpmPaths) is { } rpm
            ? arguments => ExternalCommand.Run(rpm, arguments)
            : null;
}
#endif
