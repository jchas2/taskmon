#if __WIN32__
namespace Task.Monitor.System.Services.WindowsServices;

public sealed class WindowsServicesSpecs
{
    public List<WindowsServiceInfo> Services { get; set; } = new();
}
#endif
