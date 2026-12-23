#if __WIN32__
namespace Task.Monitor.System.Services.WindowsServices;

public sealed class WindowsServicesInfo
{
    public WindowsServicesSpecs Specs { get; set; } = new();
}
#endif
