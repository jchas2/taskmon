using Task.Monitor.System.Services.Startup;

namespace Task.Monitor.Tests.Gui.Controls.Startup;

internal static class StartupTestSources
{
#if __WIN32__
    public const StartupEntrySource Primary       = StartupEntrySource.RunKey;
    public const string             PrimaryText   = "Run";
    public const StartupEntrySource Secondary     = StartupEntrySource.StartupFolder;
    public const string             SecondaryText = "Startup Folder";
#endif
#if __APPLE__
    public const StartupEntrySource Primary       = StartupEntrySource.LaunchAgent;
    public const string             PrimaryText   = "Launch Agent";
    public const StartupEntrySource Secondary     = StartupEntrySource.LoginHelper;
    public const string             SecondaryText = "Login Helper";
#endif
#if __LINUX__
    public const StartupEntrySource Primary       = StartupEntrySource.Autostart;
    public const string             PrimaryText   = "Autostart";
    public const StartupEntrySource Secondary     = StartupEntrySource.SystemdUnit;
    public const string             SecondaryText = "systemd Unit";
#endif
}
