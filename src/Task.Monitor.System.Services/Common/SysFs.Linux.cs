#if __LINUX__
using System.Globalization;

namespace Task.Monitor.System.Services.Common;

// Reads the one-value files under /sys when building specs. They are read rarely, so these go
// through File; a missing file, or one the driver refuses to read (speed on a link that's down
// fails with EINVAL), gives null.
internal static class SysFs
{
    internal static long? ReadLong(string path) =>
        ReadText(path) is { } text && long.TryParse(
            text,
            NumberStyles.AllowLeadingSign,
            CultureInfo.InvariantCulture,
            out long value)
            ? value
            : null;

    internal static string? ReadText(string path)
    {
        try {
            return File.Exists(path) && File.ReadAllText(path).Trim() is { Length: > 0 } text
                ? text
                : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            return null;
        }
    }

    // The target of a /sys link, such as /sys/block/sda, as an absolute path under /sys/devices.
    internal static string? ResolveLink(string path)
    {
        try {
            return Directory.ResolveLinkTarget(path, returnFinalTarget: true)?.FullName;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            return null;
        }
    }
}
#endif
