#if __LINUX__
namespace Task.Monitor.System.Services.SystemdServices;

// A unit's ActiveState and SubState, as one status.
public enum SystemdServiceStatus
{
    Running,
    Exited,
    StartPending,
    StopPending,
    Stopped,
    Failed,
    Unknown
}
#endif
