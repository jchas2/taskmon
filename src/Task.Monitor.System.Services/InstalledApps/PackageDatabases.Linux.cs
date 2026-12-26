#if __LINUX__
namespace Task.Monitor.System.Services.InstalledApps;

// The distribution's package databases: dpkg (Debian, Ubuntu), rpm (Fedora,
// openSUSE), then pacman (Arch).
internal sealed class PackageDatabases(PackagedFiles files)
{
    private readonly DpkgDatabase   dpkg   = new(files);
    private readonly PacmanDatabase pacman = new(files);
    private readonly RpmDatabase    rpm    = new(files);

    public Dictionary<string, PackageOwner> FindOwners(IReadOnlyCollection<string> paths, List<string> notes)
    {
        Dictionary<string, PackageOwner> byPath = dpkg.FindOwners(paths, notes);

        foreach ((string path, PackageOwner owner) in rpm.FindOwners(paths.Where(path => !byPath.ContainsKey(path)).ToList(), notes)) {
            byPath.TryAdd(path, owner);
        }

        foreach ((string path, PackageOwner owner) in pacman.FindOwners(paths.Where(path => !byPath.ContainsKey(path)), notes)) {
            byPath.TryAdd(path, owner);
        }

        return byPath;
    }
}
#endif
