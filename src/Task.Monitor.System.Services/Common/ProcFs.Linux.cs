#if __LINUX__
using System.Buffers.Text;
using System.Runtime.InteropServices;
using Task.Monitor.Interop.Unix;

namespace Task.Monitor.System.Services.Common;

// Reads and parses the small text files under /proc. Reads go through the runtime's native shim
// rather than FileStream, so a process that exits mid-read or a file this user can't read costs a
// failed system call and an errno, not an exception: taskmon reads hundreds of these a second.
internal static class ProcFs
{
    private const int FallbackClockTicksPerSecond = 100;

    // proc_pid_stat(5) numbers the fields from 1, and the first one after the command name is 3.
    private const int FirstFieldAfterName = 3;

    private static DateTime bootTimeUtc;
    private static long     clockTicksPerSecond;

    internal static DateTime BootTimeUtc
    {
        get {
            if (bootTimeUtc == default) {
                byte[] buffer = new byte[16384];
                int    length = Read("/proc/stat", ref buffer, out _);

                bootTimeUtc = length > 0 && TryGetValue(
                    buffer.AsSpan(0, length),
                    "btime"u8,
                    0,
                    out long seconds)
                    ? DateTime.UnixEpoch.AddSeconds(seconds)
                    : DateTime.UnixEpoch;
            }

            return bootTimeUtc;
        }
    }

    internal static long ClockTicksPerSecond
    {
        get {
            if (clockTicksPerSecond == 0) {
                // USER_HZ, the unit of the CPU times in /proc. It is 100 on every architecture .NET runs on,
                // but read rather than assumed.
                long ticks = Sys.SysConf(Sys.PAL_SC_CLK_TCK);
                clockTicksPerSecond = ticks > 0 ? ticks : FallbackClockTicksPerSecond;
            }

            return clockTicksPerSecond;
        }
    }

    internal static ReadOnlySpan<byte> GetWord(ReadOnlySpan<byte> text, int index)
    {
        int position = 0;

        for (int word = 0; ; word++) {
            while (position < text.Length && IsSeparator(text[position])) {
                position++;
            }

            if (position == text.Length) {
                return [];
            }

            int start = position;

            while (position < text.Length && !IsSeparator(text[position])) {
                position++;
            }

            if (word == index) {
                return text[start..position];
            }
        }
    }

    private static bool IsSeparator(byte character) => character is (byte)' ' or (byte)'\t' or (byte)'\n';

    // Reads a whole file into buffer, growing it if the file doesn't fit. Returns the length read,
    // or -1 with the errno in error.
    internal static unsafe int Read(string path, ref byte[] buffer, out int error)
    {
        nint fd = Sys.Open(path, Sys.PAL_O_RDONLY | Sys.PAL_O_CLOEXEC, 0);

        if (fd < 0) {
            error = Marshal.GetLastPInvokeError();
            return -1;
        }

        try {
            int length = 0;

            while (true) {
                if (length == buffer.Length) {
                    Array.Resize(ref buffer, buffer.Length * 2);
                }

                int read;

                fixed (byte* free = buffer.AsSpan(length)) {
                    read = Sys.Read(fd, free, buffer.Length - length);
                }

                if (read < 0) {
                    error = Marshal.GetLastPInvokeError();
                    return -1;
                }

                if (read == 0) {
                    error = 0;
                    return length;
                }

                length += read;
            }
        }
        finally {
            Sys.Close(fd);
        }
    }

    // Reads a file holding one number for the sensor and counter files under /sys.
    internal static long? ReadNumber(string path, ref byte[] buffer)
    {
        int length = Read(path, ref buffer, out _);

        return length > 0 && Utf8Parser.TryParse(buffer.AsSpan(0, length), out long value, out _) 
            ? value 
            : null;
    }

    internal static bool TryGetStatField(ReadOnlySpan<byte> fields, int number, out long value)
    {
        ReadOnlySpan<byte> field = GetWord(fields, number - FirstFieldAfterName);

        return Utf8Parser.TryParse(field, out value, out int consumed) && consumed == field.Length && consumed > 0;
    }

    internal static bool TryGetValue(
        ReadOnlySpan<byte> text,
        ReadOnlySpan<byte> key,
        int                index,
        out long           value)
    {
        // Retrieves a value from text using the key and indexer. Example text record: 
        // Name:\tbash\nUmask:\t0022\nUid:\t1000\t1001\t1000\t1000\nVmRSS:\t    5120 kB\nRssAnon:\t    1792 kB\n"u8;
        int lineStart = 0;

        while (lineStart < text.Length) {
            ReadOnlySpan<byte> line = text[lineStart..];
            int                end  = line.IndexOf((byte)'\n');

            if (end >= 0) {
                line = line[..end];
            }

            if (line.StartsWith(key) && line.Length > key.Length && line[key.Length] is (byte)' ' or (byte)'\t') {
                ReadOnlySpan<byte> word = GetWord(line[key.Length..], index);

                return Utf8Parser.TryParse(word, out value, out int consumed) && consumed == word.Length && consumed > 0;
            }

            if (end < 0) {
                break;
            }

            lineStart += end + 1;
        }

        value = 0;
        return false;
    }

    internal static bool TrySplitStat(ReadOnlySpan<byte> stat, out ReadOnlySpan<byte> name, out ReadOnlySpan<byte> fields)
    {
        // A stat line is "pid (name) state ppid ...", and the name can itself hold spaces and
        // parentheses, so it runs to the last ')'. Splits off the name and the fields after it.
        int open  = stat.IndexOf((byte)'(');
        int close = stat.LastIndexOf((byte)')');

        if (open < 0 || close < open || close + 2 > stat.Length) {
            name   = [];
            fields = [];
            return false;
        }

        name   = stat[(open + 1)..close];
        fields = stat[(close + 2)..];
        return true;
    }
}
#endif
