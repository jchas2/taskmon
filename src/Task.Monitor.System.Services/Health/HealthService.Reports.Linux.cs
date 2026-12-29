#if __LINUX__
using System.Diagnostics;
using Task.Monitor.System.Services.Common;
using Task.Monitor.System.Services.Disk;

namespace Task.Monitor.System.Services.Health;

public partial class HealthService
{
    private const int    CommLength       = 15;
    private const string MachineIdFile    = "/etc/machine-id";
    private const string SystemJournal    = "system.journal";

    private static readonly TimeSpan crashFileDelay  = TimeSpan.FromMinutes(2);
    private static readonly string[] busctlPaths     = ["/usr/bin/busctl", "/bin/busctl"];
    private static readonly string[] journalctlPaths = ["/usr/bin/journalctl", "/bin/journalctl"];
    private static readonly string[] journalFolders  = ["/var/log/journal", "/run/log/journal"];

    private readonly UdisksDriveHealth? udisks = ExternalCommand.Find(busctlPaths) is { } busctl
        ? new UdisksDriveHealth(arguments => ExternalCommand.Run(busctl, arguments))
        : null;

    private JournalReports?        journal;
    private (int Hours, int Limit) journalSettings;
    private bool                   drivesDescribed;
    private bool                   reportsDescribed;
    private bool?                  systemJournalReadable;

    private static bool CanDetectHungApps => false;

    internal static bool CanReadSystemJournal(string? machineId, IEnumerable<string> folders)
    {
        if (string.IsNullOrWhiteSpace(machineId)) {
            return false;
        }

        foreach (string folder in folders) {
            string path = Path.Combine(folder, machineId.Trim(), SystemJournal);

            try {
                if (File.Exists(path)) {
                    using FileStream stream = File.OpenRead(path);
                    return true;
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                return false;
            }
        }

        return false;
    }

    private void Describe(List<string>? notes)
    {
        foreach (string note in notes ?? []) {
            Trace.WriteLine($"{ServiceName}: {note}");
        }
    }

    internal static bool IsReadOnlyMount(IEnumerable<string> mountInfoLines, string mountPoint) =>
        MountInfo.Find(MountInfo.Parse(mountInfoLines), mountPoint) is { IsReadOnly: true };

    // Snap packages are mounted read-only and always 100% full, we don't want to count them as full volumes.
    internal static bool IsReadOnlyVolume(string name) =>
        MountInfo.Find(MountInfo.Read(), name) is { IsReadOnly: true };

    private IReadOnlyList<DriveHealth> ReadDrives(DiskInfo? disks)
    {
        if (disks is null) {
            return [];
        }

        List<string>? notes = drivesDescribed ? null : [];

        drivesDescribed = true;

        if (udisks is null) {
            notes?.Add("busctl NOT FOUND, so NVMe health isn't read");
            Describe(notes);
            return [];
        }

        IReadOnlyList<DriveHealth> drives = udisks.Read(disks.Specs.Devices, notes);

        Describe(notes);

        return drives;
    }

    // Not supported on Linux.
    private static IReadOnlyCollection<int> ReadHungProcessIds() => [];

    private static string? ReadMachineId()
    {
        try {
            return File.ReadAllText(MachineIdFile);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            return null;
        }
    }

    private IReadOnlyList<HealthReport> ReadReports(int lookbackHours, int limit)
    {
        if (lookbackHours == 0 || limit == 0) {
            return [];
        }

        DateTime      cutoffUtc = DateTime.UtcNow.AddHours(-lookbackHours);
        List<string>? notes     = reportsDescribed ? null : [];

        reportsDescribed = true;

        // A changed lookback or limit is read again from the start.
        if (journalSettings != (lookbackHours, limit)) {
            journal         = null;
            journalSettings = (lookbackHours, limit);
        }

        if (systemJournalReadable is null) {
            systemJournalReadable = CanReadSystemJournal(ReadMachineId(), journalFolders);

            if (systemJournalReadable == false) {
                notes?.Add("journal: system journal NOT READABLE, so kernel messages and unexpected restarts are left out " +
                           "(the adm and systemd-journal groups can read it)");
            }
        }

        if (journal is null && ExternalCommand.Find(journalctlPaths) is { } journalctl) {
            journal = new JournalReports(arguments => ExternalCommand.Run(journalctl, arguments));
        }

        List<HealthReport> reports = journal?.Read(
            cutoffUtc,
            limit,
            systemJournalReadable == true,
            notes) ?? [];

        if (journal is null) {
            notes?.Add("journalctl NOT FOUND, so kernel messages and crash records aren't read");
        }

        if (Directory.Exists(ApportReports.CrashFolder)) {
            List<HealthReport> crashFiles = ApportReports.Read(ApportReports.CrashFolder, cutoffUtc);

            notes?.Add($"apport: {crashFiles.Count} crash reports in {ApportReports.CrashFolder}");
            reports.AddRange(WithoutKernelFaults(crashFiles, reports));
        }

        Describe(notes);

        return reports
            .OrderByDescending(report => report.TimeUtc)
            .Take(limit)
            .ToList();
    }

    internal static IEnumerable<HealthReport> WithoutKernelFaults(IEnumerable<HealthReport> crashFiles, IReadOnlyList<HealthReport> journal) =>
        crashFiles.Where(crash => !journal.Any(fault =>
            fault.Cause == HealthReportCause.AppError &&
            fault.App == crash.App[..Math.Min(crash.App.Length, CommLength)] &&
            (crash.TimeUtc - fault.TimeUtc).Duration() <= crashFileDelay));
}
#endif
