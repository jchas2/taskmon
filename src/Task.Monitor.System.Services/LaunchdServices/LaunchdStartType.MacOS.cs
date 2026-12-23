#if __APPLE__
namespace Task.Monitor.System.Services.LaunchdServices;

public enum LaunchdStartType
{
    KeepAlive,
    AtLoad,
    OnDemand
}
#endif
