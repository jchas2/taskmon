#if __LINUX__
namespace Task.Monitor.System.Services.InstalledApps;

public partial class InstalledAppsService
{
    // TODO: Linux - .desktop entries, plus dpkg/rpm, Flatpak and Snap package lists.
    private partial InstalledAppsSpecs ScanInstalledApps() => new();
}
#endif
