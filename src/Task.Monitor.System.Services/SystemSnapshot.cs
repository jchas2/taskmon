using Task.Monitor.System.Services.Cpu;
using Task.Monitor.System.Services.Disk;
using Task.Monitor.System.Services.DiskSpace;
using Task.Monitor.System.Services.Drivers;
using Task.Monitor.System.Services.Gpu;
using Task.Monitor.System.Services.Health;
using Task.Monitor.System.Services.InstalledApps;
#if __APPLE__
using Task.Monitor.System.Services.LaunchdServices;
#endif
using Task.Monitor.System.Services.Memory;
using Task.Monitor.System.Services.Network;
using Task.Monitor.System.Services.Npu;
using Task.Monitor.System.Services.Power;
using Task.Monitor.System.Services.Process;
using Task.Monitor.System.Services.Soc;
using Task.Monitor.System.Services.Startup;
#if __LINUX__
using Task.Monitor.System.Services.SystemdServices;
#endif
using Task.Monitor.System.Services.Thermal;
#if __WIN32__
using Task.Monitor.System.Services.WindowsServices;
#endif

namespace Task.Monitor.System.Services;

public sealed record SystemSnapshot
{
    public long                         Sequence        { get; init; }
    public DateTime                     TimestampUtc    { get; init; }
    public CpuInfo?                     Cpu             { get; init; }
    public MemoryInfo?                  Memory          { get; init; }
    public GpuInfo?                     Gpu             { get; init; }
    public NpuInfo?                     Npu             { get; init; }
    public DiskInfo?                    Disk            { get; init; }
    public DiskSpaceInfo?               DiskSpace       { get; init; }
    public NetworkInfo?                 Network         { get; init; }
    public ProcessInfo?                 Processes       { get; init; }
    public StartupInfo?                 Startup         { get; init; }
    public InstalledAppsInfo?           InstalledApps   { get; init; }
    public ThermalInfo?                 Thermal         { get; init; }
    public PowerInfo?                   Power           { get; init; }
    public SocInfo?                     Soc             { get; init; }
#if __WIN32__
    public WindowsServicesInfo?         WindowsServices { get; init; }
#endif
#if __APPLE__
    public LaunchdServicesInfo?         LaunchdServices { get; init; }
#endif
#if __LINUX__
    public SystemdServicesInfo?         SystemdServices { get; init; }
#endif
    public DriversInfo?                 Drivers         { get; init; }
    public HealthInfo?                  Health          { get; init; }
    public IReadOnlyList<ServiceHealth> Services        { get; init; } = [];
}
