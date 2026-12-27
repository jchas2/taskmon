#if __LINUX__
using System.Runtime.Versioning;
using Task.Monitor.System.Services.Health;

namespace Task.Monitor.System.Services.Tests.Health;

public sealed class HealthServiceReportsTests : IDisposable
{
    private const string MachineId = "81697e9ee5334f6595aee7f64abd396d";

    private static readonly DateTime nowUtc = new(
        2026,
        12,
        27,
        12,
        0,
        0,
        DateTimeKind.Utc);

    private readonly string folder = Directory.CreateTempSubdirectory("taskmon-journal-").FullName;

    [SkippableFact]
    [SupportedOSPlatform("linux")]
    public void An_Unreadable_System_Journal_Is_Not_Readable()
    {
        Skip.If(Environment.IsPrivilegedProcess, "root can read any file");

        string journal = Path.Combine(folder, MachineId, "system.journal");

        Directory.CreateDirectory(Path.GetDirectoryName(journal)!);
        File.WriteAllText(journal, string.Empty);
        File.SetUnixFileMode(journal, UnixFileMode.None);

        Assert.False(HealthService.CanReadSystemJournal(MachineId, [folder]));
    }

    [Fact]
    public void A_Crash_File_Of_A_Fault_The_Kernel_Reported_Is_Left_Out()
    {
        HealthReport fault = Report(HealthReportCause.AppError, "gnome-control-c", nowUtc);
        HealthReport same  = Report(HealthReportCause.CrashReport, "gnome-control-center", nowUtc.AddSeconds(40));
        HealthReport later = Report(HealthReportCause.CrashReport, "gnome-control-center", nowUtc.AddMinutes(30));
        HealthReport other = Report(HealthReportCause.CrashReport, "evince", nowUtc.AddSeconds(10));

        Assert.Equal([later, other], HealthService.WithoutKernelFaults([same, later, other], [fault]));
    }

    [Fact]
    public void A_Readable_System_Journal_In_Either_Folder_Is_Found()
    {
        string runtime = Path.Combine(folder, "run");

        Directory.CreateDirectory(Path.Combine(runtime, MachineId));
        File.WriteAllText(Path.Combine(runtime, MachineId, "system.journal"), string.Empty);

        Assert.True(HealthService.CanReadSystemJournal(MachineId + "\n", [Path.Combine(folder, "var"), runtime]));
    }

    public void Dispose() => Directory.Delete(folder, recursive: true);

    [Fact]
    public void No_Machine_Id_Or_Journal_Is_Not_Readable()
    {
        Assert.False(HealthService.CanReadSystemJournal(null, [folder]));
        Assert.False(HealthService.CanReadSystemJournal(MachineId, [folder]));
    }

    private static HealthReport Report(HealthReportCause cause, string app, DateTime timeUtc) =>
        new() { TimeUtc = timeUtc, Cause = cause, App = app };
}
#endif
