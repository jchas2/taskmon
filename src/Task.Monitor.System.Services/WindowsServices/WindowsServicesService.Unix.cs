#if __UNIX__
namespace Task.Monitor.System.Services.WindowsServices;

// macOS and Linux have no Windows Service Control Manager, so the Windows services list is empty.
public partial class WindowsServicesService
{
    private partial ServiceControlOutcome ApplyControl(string serviceName, bool start) =>
        new(ServiceControlResult.NotSupported);

    private partial IReadOnlyList<(string ServiceName, WindowsServiceStatus Status, int ProcessId)> QueryStatuses() => [];

    private partial WindowsServicesSpecs ScanServices() => new();
}
#endif
