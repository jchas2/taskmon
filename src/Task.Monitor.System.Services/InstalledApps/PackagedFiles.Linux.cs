#if __LINUX__
namespace Task.Monitor.System.Services.InstalledApps;

internal sealed record PackagedFiles(string Name, Func<string, bool> Matches)
{
    // App launchers: .desktop files in an applications folder, such as /usr/share/applications.
    public static PackagedFiles Launchers { get; } = new(
        "launchers",
        path => path.EndsWith(".desktop", StringComparison.Ordinal) && path.Contains("/applications/", StringComparison.Ordinal));

    // XDG autostart entries: /etc/xdg/autostart/*.desktop, and systemd user units.
    public static PackagedFiles StartupFiles { get; } = new(
        "startup files",
        path => path.Contains("/autostart/", StringComparison.Ordinal) || path.Contains("/systemd/user/", StringComparison.Ordinal));
}
#endif
