#if __LINUX__
namespace Task.Monitor.System.Services.Startup;

public partial class StartupService
{
    // TODO: Linux - Hidden=true in an autostart .desktop override, or systemctl enable/disable.
    private partial StartupToggleResult ApplyEnabled(StartupEntry entry, bool enabled) =>
        StartupToggleResult.NotSupported;
}
#endif
