#if __LINUX__
using Task.Monitor.System.Services.InstalledApps;

namespace Task.Monitor.System.Services.Tests.InstalledApps;

public sealed class PackagedFilesTests
{
    private static readonly string[] packageFiles = [
        "/usr/share/applications/a.desktop",
        "/usr/share/applications",
        "/usr/share/applications/kde4/b.desktop",
        "/etc/xdg/autostart/c.desktop",
        "/usr/share/applications/mimeinfo.cache",
        "/usr/lib/systemd/user/pipewire.service",
        "/usr/lib/systemd/user/sockets.target.wants/pipewire.socket",
        "/usr/lib/systemd/system/ssh.service",
        "/usr/bin/pipewire"
    ];

    [Fact]
    public void Launchers_Are_Desktop_Files_In_An_Applications_Folder() =>
        Assert.Equal(
            ["/usr/share/applications/a.desktop", "/usr/share/applications/kde4/b.desktop"],
            packageFiles.Where(PackagedFiles.Launchers.Matches));

    [Fact]
    public void Startup_Files_Are_Autostart_Entries_And_Systemd_User_Units() =>
        Assert.Equal(
            ["/etc/xdg/autostart/c.desktop", "/usr/lib/systemd/user/pipewire.service", "/usr/lib/systemd/user/sockets.target.wants/pipewire.socket"],
            packageFiles.Where(PackagedFiles.StartupFiles.Matches));
}
#endif
