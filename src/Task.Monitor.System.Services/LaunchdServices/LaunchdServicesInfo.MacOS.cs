#if __APPLE__
namespace Task.Monitor.System.Services.LaunchdServices;

public sealed class LaunchdServicesInfo
{
    public LaunchdServicesSpecs Specs { get; set; } = new();
}
#endif
