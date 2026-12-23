using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32;

namespace Task.Monitor.System.Native;

public static class Win32StringHelper
{
    public static string FromNullTerminated(ReadOnlySpan<char> buffer)
    {
        int terminator = buffer.IndexOf('\0');

        return terminator >= 0
            ? buffer[..terminator].ToString()
            : buffer.ToString();
    }

    public static string FromNullTerminatedAnsi(ReadOnlySpan<byte> buffer)
    {
        int terminator = buffer.IndexOf((byte)0);

        if (terminator >= 0) {
            buffer = buffer[..terminator];
        }

        // Decoded as Latin1 which maps evey byte to char.
        return Encoding.Latin1.GetString(buffer);
    }

    [SupportedOSPlatform("windows")]
    public static string HiveShortName(RegistryHive hive) => hive switch {
        RegistryHive.LocalMachine => "HKLM",
        RegistryHive.CurrentUser  => "HKCU",
                                _ => hive.ToString()
    };

    // Parse array of strings from one buffer separated by NULL and a double NULL to terminate.
    public static string[] ParseMultiSz(ReadOnlySpan<char> buffer)
    {
        List<string> values = new();

        while (!buffer.IsEmpty)
        {
            int terminator = buffer.IndexOf('\0');

            if (terminator < 0) {
                values.Add(buffer.ToString());
                break;
            }

            if (terminator == 0) {
                break;
            }

            values.Add(buffer[..terminator].ToString());
            buffer = buffer[(terminator + 1)..];
        }

        return values.ToArray();
    }
}
