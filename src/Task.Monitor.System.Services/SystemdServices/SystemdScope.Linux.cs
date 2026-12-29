#if __LINUX__
namespace Task.Monitor.System.Services.SystemdServices;

// The manager a unit belongs to: the system's, or the target user's own (systemctl --user).
public enum SystemdScope
{
    System,
    User
}
#endif
