#if __WIN32__
namespace Task.Monitor.System.Services.WindowsServices;

public enum WindowsServiceStartType
{
    BootStart,
    SystemStart,
    AutomaticStart,
    ManualStart,
    Disabled
}
#endif
