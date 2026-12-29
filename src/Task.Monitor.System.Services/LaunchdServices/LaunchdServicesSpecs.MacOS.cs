#if __APPLE__
namespace Task.Monitor.System.Services.LaunchdServices;

public sealed class LaunchdServicesSpecs
{
    public List<LaunchdServiceInfo> Services { get; set; } = new();
}
#endif
