#if __WIN32__
using System.Diagnostics;
using Task.Monitor.Interop.Win32;

namespace Task.Monitor.System.Services.WindowsServices;

public sealed class WindowsServicesService : WorkerService
{
    private const int ERROR_ACCESS_DENIED               = 5;
    private const int ERROR_DEPENDENT_SERVICES_RUNNING  = 1051;
    private const int ERROR_INVALID_SERVICE_CONTROL     = 1052;
    private const int ERROR_SERVICE_REQUEST_TIMEOUT     = 1053;
    private const int ERROR_SERVICE_ALREADY_RUNNING     = 1056;
    private const int ERROR_SERVICE_DISABLED            = 1058;
    private const int ERROR_SERVICE_DOES_NOT_EXIST      = 1060;
    private const int ERROR_SERVICE_CANNOT_ACCEPT_CTRL  = 1061;
    private const int ERROR_SERVICE_NOT_ACTIVE          = 1062;
    private const int ERROR_SERVICE_DEPENDENCY_FAIL     = 1068;
    private const int ERROR_SERVICE_DEPENDENCY_DELETED  = 1075;

    private const int RescanEveryCycles = 40;
    private const int StatusEveryCycles = 10;

    private readonly ServiceControlQueue controlQueue = new();

    private WindowsServicesSpecs servicesSpecs = new();

    private int cyclesSinceScan;
    private int cyclesSinceStatus;

    private ServiceControlOutcome ApplyControl(string serviceName, bool start)
    {
        int error = start
            ? ServiceControlManager.StartService(serviceName)
            : ServiceControlManager.StopService(serviceName);

        ServiceControlResult result = ToControlResult(error);

        return result == ServiceControlResult.DependentsRunning
            ? new ServiceControlOutcome(result, error, ServiceControlManager.RunningDependents(serviceName))
            : new ServiceControlOutcome(result, error);
    }

    internal static Dictionary<int, WindowsServiceInfo> MapProcesses(IEnumerable<WindowsServiceInfo> services)
    {
        Dictionary<int, WindowsServiceInfo> map = new();

        foreach (WindowsServiceInfo service in services) {
            if (service.ProcessId != 0 &&
                service.Status is WindowsServiceStatus.Running
                               or WindowsServiceStatus.StartPending
                               or WindowsServiceStatus.StopPending
                               or WindowsServiceStatus.PausePending
                               or WindowsServiceStatus.Paused) {

                map[service.ProcessId] = service;
            }
        }

        return map;
    }

    protected override void OnDoWork(CancellationToken cancellationToken)
    {
        bool rescan = controlQueue.Apply(ApplyControl, servicesSpecs, DateTime.UtcNow);

        if (RescanDue(ref cyclesSinceScan, RescanEveryCycles) || rescan) {
            servicesSpecs     = ScanServices();
            cyclesSinceScan   = 0;
            cyclesSinceStatus = 0;
        }
        else if (controlQueue.IsFollowing || ++cyclesSinceStatus >= StatusEveryCycles) {
            UpdateStatuses(servicesSpecs, QueryStatuses());
            cyclesSinceStatus = 0;
        }

        controlQueue.Settle(servicesSpecs, DateTime.UtcNow);

        Publish(new WindowsServicesInfo { Specs = servicesSpecs });
    }

    protected override void OnStart()
    {
        servicesSpecs = ScanServices();
        Trace.WriteLine(servicesSpecs.Services.Count > 0
            ? $"{ServiceName}: {servicesSpecs.Services.Count} services"
            : $"{ServiceName}: services FAILED, none read, see the service manager error above");
    }

    private IReadOnlyList<(string ServiceName, WindowsServiceStatus Status, int ProcessId)> QueryStatuses() =>
        ServiceControlManager.EnumerateServices(
            WinService.SERVICE_WIN32,
            nameof(QueryStatuses),
            (_, entry) => (entry.ServiceName, entry.Status, entry.ProcessId));

    public void RequestControl(string serviceName, bool start, Action<ServiceControlOutcome> completed)
    {
        controlQueue.Enqueue(serviceName, start, completed);
        Wake();
    }

    private WindowsServicesSpecs ScanServices()
    {
        WindowsServicesSpecs specs = new();

        specs.Services.AddRange(WindowsServiceEnumerator.GetServices());

        specs.Services.Sort(static (left, right) =>
            string.Compare(left.DisplayName, right.DisplayName, StringComparison.OrdinalIgnoreCase));

        return specs;
    }

    internal static ServiceControlResult ToControlResult(int error) => error switch {
        0                                 => ServiceControlResult.Succeeded,
        ERROR_SERVICE_ALREADY_RUNNING     => ServiceControlResult.Succeeded,
        ERROR_SERVICE_NOT_ACTIVE          => ServiceControlResult.Succeeded,
        ERROR_ACCESS_DENIED               => ServiceControlResult.AccessDenied,
        ERROR_SERVICE_DISABLED            => ServiceControlResult.Disabled,
        ERROR_DEPENDENT_SERVICES_RUNNING  => ServiceControlResult.DependentsRunning,
        ERROR_SERVICE_DEPENDENCY_FAIL     => ServiceControlResult.DependencyFailed,
        ERROR_SERVICE_DEPENDENCY_DELETED  => ServiceControlResult.DependencyFailed,
        ERROR_INVALID_SERVICE_CONTROL     => ServiceControlResult.CannotStop,
        ERROR_SERVICE_CANNOT_ACCEPT_CTRL  => ServiceControlResult.Busy,
        ERROR_SERVICE_DOES_NOT_EXIST      => ServiceControlResult.NotFound,
        ERROR_SERVICE_REQUEST_TIMEOUT     => ServiceControlResult.TimedOut,
                                        _ => ServiceControlResult.Failed
    };

    internal static void UpdateStatuses(
        WindowsServicesSpecs                                                            specs,
        IReadOnlyList<(string ServiceName, WindowsServiceStatus Status, int ProcessId)> statuses)
    {
        Dictionary<string, (WindowsServiceStatus Status, int ProcessId)> byName = new(StringComparer.OrdinalIgnoreCase);

        foreach ((string serviceName, WindowsServiceStatus status, int processId) in statuses) {
            byName[serviceName] = (status, processId);
        }

        foreach (WindowsServiceInfo service in specs.Services) {
            if (byName.TryGetValue(service.ServiceName, out (WindowsServiceStatus Status, int ProcessId) current)) {
                service.Status    = current.Status;
                service.ProcessId = current.ProcessId;
            }
        }
    }
}
#endif
