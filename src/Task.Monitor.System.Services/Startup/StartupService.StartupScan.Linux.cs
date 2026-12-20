#if __LINUX__
namespace Task.Monitor.System.Services.Startup;

public partial class StartupService
{
    // TODO: Linux - XDG autostart entries (~/.config/autostart, /etc/xdg/autostart) and enabled
    // systemd units.
    private partial StartupSpecs ScanStartup() => new();
}
#endif
