#if __LINUX__
using System.Text.RegularExpressions;
using Task.Monitor.System.Services.Disk;

namespace Task.Monitor.System.Services.Health;

public partial class HealthService
{
    private const string MountInfo = "/proc/self/mountinfo";

    private static bool CanDetectHungApps => false;

    // A mountinfo line's fields are: mount id, parent id, major:minor, root, mount point, mount
    // options, then more. The mount point is escaped: \040 for a space, and likewise for tab,
    // newline and backslash.
    internal static bool IsReadOnlyMount(IEnumerable<string> mountInfoLines, string mountPoint)
    {
        string wanted   = mountPoint.Length > 1 ? mountPoint.TrimEnd('/') : mountPoint;
        bool   readOnly = false;

        foreach (string line in mountInfoLines) {
            string[] fields = line.Split(' ');

            // A later mount on the same point hides the earlier ones, so the last match wins.
            if (fields.Length > 5 && UnescapeMountField(fields[4]) == wanted) {
                readOnly = fields[5].Split(',').Contains("ro");
            }
        }

        return readOnly;
    }

    // Snap packages are mounted read-only and always 100% full, so they must not count as full volumes.
    internal static bool IsReadOnlyVolume(string name)
    {
        try {
            return IsReadOnlyMount(File.ReadLines(MountInfo), name);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            return false;
        }
    }

    // TODO: Linux - SMART and NVMe health logs, as on Windows.
    private static IReadOnlyList<DriveHealth> ReadDrives(DiskInfo? disks) => [];

    private static IReadOnlyCollection<int> ReadHungProcessIds() => [];

    // TODO: Linux - crashes from systemd-coredump (coredumpctl) and the journal.
    private static IReadOnlyList<HealthReport> ReadReports(int lookbackHours, int limit) => [];

    private static string UnescapeMountField(string field) =>
        field.Contains('\\')
            ? Regex.Replace(field, @"\\([0-7]{3})", match => ((char)Convert.ToInt32(match.Groups[1].Value, 8)).ToString())
            : field;
}
#endif
