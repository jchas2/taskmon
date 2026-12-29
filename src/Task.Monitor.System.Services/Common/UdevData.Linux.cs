#if __LINUX__
using System.Globalization;
using System.Text;

namespace Task.Monitor.System.Services.Common;

// The properties udev recorded for a device, from /run/udev/data. Every user can read these files,
// and they hold names and serial numbers that aren't in /sys.
internal static class UdevData
{
    private const string DataFolder = "/run/udev/data";

    // Values that end _ENC escape each unsafe byte as \xNN; the plain value ..has _ in its place.
    internal static string? GetText(IReadOnlyDictionary<string, string> properties, string key) =>
        properties.TryGetValue(key + "_ENC", out string? encoded) && Unescape(encoded).Trim() is { Length: > 0 } text
            ? text
            : properties.TryGetValue(key, out string? plain) && plain.Trim() is { Length: > 0 } value
                ? value
                : null;

    internal static Dictionary<string, string> Parse(IEnumerable<string> lines)
    {
        Dictionary<string, string> properties = new(StringComparer.Ordinal);

        foreach (string line in lines) {
            int equals = line.IndexOf('=');

            if (line.StartsWith("E:", StringComparison.Ordinal) && equals > 2) {
                properties[line[2..equals]] = line[(equals + 1)..];
            }
        }

        return properties;
    }

    internal static Dictionary<string, string> Read(string deviceId)
    {
        string path = Path.Combine(DataFolder, deviceId);

        try {
            return File.Exists(path) 
                ? Parse(File.ReadLines(path)) 
                : new(StringComparer.Ordinal);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            return new(StringComparer.Ordinal);
        }
    }

    internal static string Unescape(string value)
    {
        if (!value.Contains("\\x", StringComparison.Ordinal)) {
            return value;
        }

        List<byte> bytes = new(value.Length);

        for (int i = 0; i < value.Length; i++) {
            if (value[i] == '\\' &&
                i + 3 < value.Length &&
                value[i + 1] == 'x' &&
                byte.TryParse(
                    value.AsSpan(i + 2, 2),
                    NumberStyles.AllowHexSpecifier,
                    CultureInfo.InvariantCulture,
                    out byte escaped)) {

                bytes.Add(escaped);
                i += 3;
                continue;
            }

            bytes.AddRange(Encoding.UTF8.GetBytes(value[i].ToString()));
        }

        return Encoding.UTF8.GetString([.. bytes]);
    }
}
#endif
