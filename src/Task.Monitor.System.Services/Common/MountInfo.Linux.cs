#if __LINUX__
using System.Globalization;
using System.Text;

namespace Task.Monitor.System.Services.Common;

internal readonly record struct MountEntry(
    int    Major,
    int    Minor,
    string Root,
    string MountPoint,
    string FileSystem,
    string Source,
    bool   IsReadOnly);

internal static class MountInfo
{
    internal const string MountInfoPath = "/proc/self/mountinfo";

    private const int FirstOptionalField = 6;
    private const int MajorMinorField    = 2;
    private const int MountOptionsField  = 5;
    private const int MountPointField    = 4;
    private const int RootField          = 3;

    internal static MountEntry? Find(IReadOnlyList<MountEntry> mounts, string mountPoint)
    {
        string wanted = mountPoint.Length > 1 ? mountPoint.TrimEnd('/') : mountPoint;

        for (int i = mounts.Count - 1; i >= 0; i--) {
            if (mounts[i].MountPoint == wanted) {
                return mounts[i];
            }
        }

        return null;
    }

    // A block device that a disk holds. Snap packages and other images mount through loop devices,
    // and zram and RAM disks hold swap and scratch space; none of them are on a disk.
    internal static bool IsDiskSource(string source) =>
        source.StartsWith("/dev/", StringComparison.Ordinal) &&
        !source.StartsWith("/dev/loop", StringComparison.Ordinal) &&
        !source.StartsWith("/dev/ram", StringComparison.Ordinal) &&
        !source.StartsWith("/dev/zram", StringComparison.Ordinal);

    private static bool IsOctal(ReadOnlySpan<char> digits) => !digits.ContainsAnyExceptInRange('0', '7');

    internal static List<MountEntry> Parse(IEnumerable<string> lines)
    {
        List<MountEntry> mounts = new();

        foreach (string line in lines) {
            if (TryParse(line, out MountEntry mount)) {
                mounts.Add(mount);
            }
        }

        return mounts;
    }

    internal static List<MountEntry> Read()
    {
        try {
            return Parse(File.ReadLines(MountInfoPath));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            return [];
        }
    }

    internal static bool TryParse(string line, out MountEntry mount)
    {
        mount = default;

        string[] fields    = line.Split(' ');
        int      separator = fields.Length > FirstOptionalField ? Array.IndexOf(fields, "-", FirstOptionalField) : -1;
        string[] numbers   = fields.Length > MajorMinorField ? fields[MajorMinorField].Split(':') : [];

        if (separator < 0 ||
            fields.Length < separator + 3 ||
            numbers.Length != 2 ||
            !int.TryParse(
                numbers[0],
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out int major) ||
            !int.TryParse(
                numbers[1],
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out int minor)) {

            return false;
        }

        mount = new MountEntry(
            major,
            minor,
            Unescape(fields[RootField]),
            Unescape(fields[MountPointField]),
            fields[separator + 1],
            Unescape(fields[separator + 2]),
            fields[MountOptionsField].Split(',').Contains("ro"));

        return true;
    }

    internal static string Unescape(string field)
    {
        if (!field.Contains('\\')) {
            return field;
        }

        StringBuilder builder = new(field.Length);

        for (int i = 0; i < field.Length; i++) {
            if (field[i] == '\\' && i + 3 < field.Length && IsOctal(field.AsSpan(i + 1, 3))) {

                builder.Append((char)Convert.ToInt32(field.Substring(i + 1, 3), 8));
                i += 3;
                continue;
            }

            builder.Append(field[i]);
        }

        return builder.ToString();
    }
}
#endif
