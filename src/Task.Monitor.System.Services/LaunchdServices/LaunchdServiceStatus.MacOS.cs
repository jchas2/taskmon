#if __APPLE__
namespace Task.Monitor.System.Services.LaunchdServices;

public enum LaunchdServiceStatus
{
    Running,
    Waiting,
    NotLoaded,
    Unknown
}
#endif
