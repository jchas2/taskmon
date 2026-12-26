#if __LINUX__
namespace Task.Monitor.System.Services.SystemdServices;

public sealed class SystemdServicesInfo
{
    public SystemdServicesSpecs Specs { get; set; } = new();
}
#endif
