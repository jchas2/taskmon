#if __LINUX__
namespace Task.Monitor.System.Services.SystemdServices;

public sealed class SystemdServicesSpecs
{
    public List<SystemdServiceInfo> Services { get; set; } = new();
}
#endif
