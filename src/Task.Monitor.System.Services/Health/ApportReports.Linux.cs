#if __LINUX__
using Task.Monitor.Cli.Utils;

namespace Task.Monitor.System.Services.Health;

// Reads the crash reports apport writes for packaged programs.
internal static class ApportReports
{
    internal const string CrashFolder = "/var/crash";

    private const string BinaryValue        = "base64";
    private const string CrashExtension     = ".crash";
    private const string CrashProblem       = "Crash";
    private const string ExecutablePathKey  = "ExecutablePath: ";
    private const int    MaxHeaderLines     = 5000;
    private const string ProblemTypeKey     = "ProblemType: ";

    internal static string DecodePath(string encoded, string root)
    {
        // The program's path from a report's name: each "_" is a "/" where the path so far is a folder,
        // so /usr/lib/x86_64-linux-gnu keeps its "_".
        string[] parts = encoded.TrimStart('_').Split('_');
        string   path  = "/" + parts[0];

        foreach (string part in parts.Skip(1)) {
            path += Directory.Exists(Path.Join(root, path)) ? "/" + part : "_" + part;
        }

        return path;
    }

    public static List<HealthReport> Read(string folder, DateTime cutoffUtc, string root = "/")
    {
        List<HealthReport> reports = [];

        try {
            if (!Directory.Exists(folder)) {
                return reports;
            }

            foreach (string file in Directory.EnumerateFiles(folder, "*" + CrashExtension)) {
                DateTime timeUtc = File.GetLastWriteTimeUtc(file);

                if (timeUtc >= cutoffUtc && ReadReport(file, timeUtc, root) is { } report) {
                    reports.Add(report);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            TraceEx.WriteLineOnce(folder, $"Skipping {folder}: {ex.Message}");
        }

        return reports;
    }

    internal static (string? ProblemType, string? ExecutablePath) ReadHeader(IEnumerable<string> lines)
    {
        string? problemType = null;

        foreach (string line in lines.Take(MaxHeaderLines)) {
            if (line.StartsWith(ProblemTypeKey, StringComparison.Ordinal)) {
                problemType = line[ProblemTypeKey.Length..].Trim();
            }
            else if (line.StartsWith(ExecutablePathKey, StringComparison.Ordinal)) {
                return (problemType, line[ExecutablePathKey.Length..].Trim());
            }
            else if (line.EndsWith(": " + BinaryValue, StringComparison.Ordinal)) {
                break;
            }
        }

        return (problemType, null);
    }

    internal static HealthReport? ReadReport(string file, DateTime timeUtc, string root)
    {
        string name    = Path.GetFileNameWithoutExtension(file);
        int    userDot = name.LastIndexOf('.');
        string encoded = userDot > 0 ? name[..userDot] : name;

        if (!encoded.StartsWith('_')) {
            return null;
        }

        (string? problemType, string? executablePath) = (null, null);

        try {
            (problemType, executablePath) = ReadHeader(File.ReadLines(file));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            // Another user's report: its name gives the program.
        }

        if (problemType is not null && problemType != CrashProblem) {
            return null;
        }

        return new HealthReport {
            TimeUtc = timeUtc,
            Cause   = HealthReportCause.CrashReport,
            App     = Path.GetFileName(executablePath ?? DecodePath(encoded, root))
        };
    }
}
#endif
