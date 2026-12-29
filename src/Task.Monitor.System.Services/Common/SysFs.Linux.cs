#if __LINUX__
using System.Globalization;
using System.Runtime.InteropServices;
using Task.Monitor.Interop.Unix;

namespace Task.Monitor.System.Services.Common;

// Reads the one-value files under /sys when building specs. They are read rarely, so these go
// through File; a missing file, or one the driver refuses to read (speed on a link that's down
// fails with EINVAL), gives null.
internal static class SysFs
{
    internal static string[] ListEntries(string folder)
    {
        try {
            return Directory.Exists(folder) ? Directory.GetFileSystemEntries(folder) : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            return [];
        }
    }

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

    internal static unsafe string? ResolveLink(string path)
    {
        // Guarantees the target of a /sys link to resolve to an absolute path.
        byte* resolved = Sys.RealPath(path);

        if (resolved == null) {
            return null;
        }

        try {
            return Marshal.PtrToStringUTF8((nint)resolved);
        }
        finally {
            Sys.Free(resolved);
        }
    }
}
#endif
