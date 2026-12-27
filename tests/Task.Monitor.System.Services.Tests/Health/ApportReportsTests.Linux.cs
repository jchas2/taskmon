#if __LINUX__
using Task.Monitor.System.Services.Health;

namespace Task.Monitor.System.Services.Tests.Health;

public sealed class ApportReportsTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("taskmon-crash-").FullName;
    private readonly string root   = Directory.CreateTempSubdirectory("taskmon-root-").FullName;

    [Fact]
    public void A_Crash_Report_Names_Its_Program()
    {
        Write(
            "_usr_bin_gnome-calculator.1000.crash",
            "ProblemType: Crash",
            "Date: Sun Dec 27 10:00:00 2026",
            "ExecutablePath: /usr/bin/gnome-calculator");

        HealthReport report = Assert.Single(ApportReports.Read(folder, DateTime.UtcNow.AddHours(-1), root));

        Assert.Equal(HealthReportCause.CrashReport, report.Cause);
        Assert.Equal("gnome-calculator", report.App);
    }

    [Fact]
    public void A_Name_Keeps_The_Underscores_That_Are_Not_Folders()
    {
        Directory.CreateDirectory(Path.Join(root, "usr/lib/x86_64-linux-gnu"));

        Assert.Equal("/usr/lib/x86_64-linux-gnu/my_tool", ApportReports.DecodePath("_usr_lib_x86_64-linux-gnu_my_tool", root));
    }

    [Fact]
    public void A_Package_Or_Kernel_Report_Is_Not_An_App_Crash()
    {
        Write("libfoo1.0.crash", "ProblemType: Package");
        Write("linux-image-6.8.0-31-generic.0.crash", "ProblemType: KernelOops");

        Assert.Empty(ApportReports.Read(folder, DateTime.UtcNow.AddHours(-1), root));
    }

    [Fact]
    public void A_Report_Of_Another_Problem_Type_Is_Skipped()
    {
        Write("_usr_bin_foo.1000.crash", "ProblemType: Bug", "ExecutablePath: /usr/bin/foo");

        Assert.Empty(ApportReports.Read(folder, DateTime.UtcNow.AddHours(-1), root));
    }

    [Fact]
    public void A_Report_Older_Than_The_Cutoff_Is_Skipped()
    {
        string path = Write("_usr_bin_foo.1000.crash", "ProblemType: Crash", "ExecutablePath: /usr/bin/foo");

        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddDays(-2));

        Assert.Empty(ApportReports.Read(folder, DateTime.UtcNow.AddHours(-24), root));
    }

    [Fact]
    public void A_Report_That_Cant_Be_Read_Is_Named_From_Its_File_Name()
    {
        Directory.CreateDirectory(Path.Join(root, "usr/sbin"));

        HealthReport? report = ApportReports.ReadReport(Path.Combine(folder, "_usr_sbin_cups-browsed.0.crash"), DateTime.UtcNow, root);

        Assert.Equal("cups-browsed", report?.App);
    }

    public void Dispose()
    {
        Directory.Delete(folder, recursive: true);
        Directory.Delete(root, recursive: true);
    }

    [Fact]
    public void The_Header_Ends_At_The_First_Binary_Value()
    {
        Assert.Equal(("Crash", (string?)null), ApportReports.ReadHeader(["ProblemType: Crash", "CoreDump: base64", " H4sICAAAAAAC/0NvcmVEdW1wAA==", "ExecutablePath: /usr/bin/late"]));
        Assert.Equal(("Crash", "/usr/bin/foo"), ApportReports.ReadHeader(["ProblemType: Crash", "Dependencies:", " libc6 2.39", "ExecutablePath: /usr/bin/foo"]));
    }

    private string Write(string name, params string[] lines)
    {
        string path = Path.Combine(folder, name);

        File.WriteAllLines(path, lines);
        return path;
    }
}
#endif
