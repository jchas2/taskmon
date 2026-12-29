#if __LINUX__
using System.Diagnostics;

namespace Task.Monitor.System.Services.SystemdServices;

public sealed class SystemdServicesService : WorkerService
{
    // A poll runs four systemctl calls even when nothing has changed, so it runs every 10 cycles, as
    // the Windows services pane polls statuses.
    private const int PollEveryCycles = 10;

    private readonly SystemdScanCache cache = new();

    private SystemdServicesSpecs servicesSpecs = new();

    private int cyclesSincePoll;

    private readonly List<string> scanNotes = new();

    protected override void OnDoWork(CancellationToken cancellationToken)
    {
        bool refresh = ConsumeRefreshRequest();

        if (refresh || ++cyclesSincePoll >= PollEveryCycles) {
            cyclesSincePoll = 0;
            servicesSpecs   = ScanServices(refresh);
        }

        Publish(new SystemdServicesInfo { Specs = servicesSpecs });
    }

    protected override void OnStart()
    {
        servicesSpecs = ScanServices(refresh: false);

        foreach (string note in scanNotes) {
            Trace.WriteLine($"{ServiceName}: {note}");
        }

        Trace.WriteLine(servicesSpecs.Services.Count > 0
            ? $"{ServiceName}: {servicesSpecs.Services.Count} systemd services"
            : $"{ServiceName}: systemd services FAILED, none read, see the error above");
    }

    // A refresh reads the unit files and every unit's details again.
    private SystemdServicesSpecs ScanServices(bool refresh)
    {
        SystemdServicesSpecs specs = new();

        scanNotes.Clear();
        specs.Services.AddRange(SystemdServiceLookup.GetServices(cache, refresh, scanNotes));

        specs.Services.Sort(static (left, right) => {
            int byScope = left.Scope.CompareTo(right.Scope);

            return byScope != 0
                ? byScope
                : string.Compare(left.Name, right.Name, StringComparison.OrdinalIgnoreCase);
        });

        return specs;
    }
}
#endif
