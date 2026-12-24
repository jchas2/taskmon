#if __LINUX__
using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.Disk;

public partial class DiskService
{
    // The kernel counts sizes and transfers in 512-byte sectors, whatever the disk's own sector size.
    private const int    SectorBytes = 512;
    private const string SysBlock    = "/sys/block";

    private readonly Dictionary<string, int> diskIndexes = new(StringComparer.Ordinal);

    internal static int CompareDiskNames(string left, string right)
    {
        // Orders kernel disk names: digits by value, so nvme2n1 comes before nvme10n1
        int leftPosition  = 0;
        int rightPosition = 0;

        while (leftPosition < left.Length && rightPosition < right.Length) {
            ReadOnlySpan<char> leftRun  = NextRun(left, ref leftPosition);
            ReadOnlySpan<char> rightRun = NextRun(right, ref rightPosition);

            bool leftDigits  = char.IsAsciiDigit(leftRun[0]);
            bool rightDigits = char.IsAsciiDigit(rightRun[0]);

            if (leftDigits != rightDigits) {
                return leftDigits ? -1 : 1;
            }

            if (leftDigits) {
                leftRun  = leftRun.TrimStart('0');
                rightRun = rightRun.TrimStart('0');
            }

            int compare = leftRun.Length != rightRun.Length
                ? leftRun.Length.CompareTo(rightRun.Length)
                : leftRun.SequenceCompareTo(rightRun);

            if (compare != 0) {
                return compare;
            }
        }

        return (left.Length - leftPosition).CompareTo(right.Length - rightPosition);
    }

    private static bool IsPhysicalDisk(string name)
    {
        string sysPath = Path.Combine(SysBlock, name);

        return Directory.Exists(Path.Combine(sysPath, "device")) &&
            SysFs.ReadLong(Path.Combine(sysPath, "size")) > 0 &&
            SysFs.ReadLong(Path.Combine(sysPath, "hidden")) != 1;
    }

    private static ReadOnlySpan<char> NextRun(string text, ref int position)
    {
        int  start  = position;
        bool digits = char.IsAsciiDigit(text[position]);

        while (position < text.Length && char.IsAsciiDigit(text[position]) == digits) {
            position++;
        }

        return text.AsSpan(start, position - start);
    }
}
#endif
