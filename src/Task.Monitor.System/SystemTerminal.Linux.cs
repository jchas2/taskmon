#if __LINUX__
namespace Task.Monitor.System;

public partial class SystemTerminal
{
    private const int    InitPid          = 1;
    private const string LinuxConsoleTerm = "linux";
    private const int    MaxAncestors     = 32;
    private const string StatusNameKey    = "Name:";
    private const string StatusParentKey  = "PPid:";
    private const string XtermProcessName = "xterm";

    private static readonly string[] xtermNames =
    [
        "xterm",
        "xterm-16color",
        "xterm-256color",
        "xterm-88color",
        "xterm-color",
        "xterm-direct",
    ];

    private static DrawingCapabilities DetectDrawingCapabilitiesInternal() =>
        DrawsBlocksWithGaps(Environment.GetEnvironmentVariable("TERM"), EnumerateAncestorNames)
            ? DrawingCapabilities.None
            : DrawingCapabilities.All;

    internal static bool DrawsBlocksWithGaps(string? term, Func<IEnumerable<string>> ancestorNames)
    {
        if (string.IsNullOrEmpty(term)) {
            return false;
        }

        // The console's font has no half blocks or corners, and st draws them straight from its font.
        if (term == LinuxConsoleTerm || IsSimpleTerminal(term)) {
            return true;
        }

        // sudo drops XTERM_VERSION, so look for xterm among the parent processes.
        return xtermNames.Contains(term) && ancestorNames().Contains(XtermProcessName);
    }

    internal static IEnumerable<string> EnumerateAncestorNames()
    {
        int pid = ReadStatus(Environment.ProcessId).ParentPid;

        for (int depth = 0; depth < MaxAncestors && pid > InitPid; depth++) {
            (string name, int parentPid) = ReadStatus(pid);

            yield return name;

            pid = parentPid;
        }
    }

    private static bool IsSimpleTerminal(string term) =>
        term is "st" or "stterm" ||
        term.StartsWith("st-",     StringComparison.Ordinal) ||
        term.StartsWith("stterm-", StringComparison.Ordinal);

    private static (string Name, int ParentPid) ReadStatus(int pid)
    {
        string name      = string.Empty;
        int    parentPid = 0;

        try {
            foreach (string line in File.ReadLines($"/proc/{pid}/status")) {
                if (line.StartsWith(StatusNameKey, StringComparison.Ordinal)) {
                    name = line[StatusNameKey.Length..].Trim();
                }
                else if (line.StartsWith(StatusParentKey, StringComparison.Ordinal)) {
                    _ = int.TryParse(line.AsSpan(StatusParentKey.Length), out parentPid);
                    break;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            // The parent has gone, or can't be read: stop looking.
            return (string.Empty, 0);
        }

        return (name, parentPid);
    }
}
#endif
