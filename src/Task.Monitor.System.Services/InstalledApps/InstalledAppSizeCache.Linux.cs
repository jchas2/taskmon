#if __LINUX__
using System.IO.Enumeration;

namespace Task.Monitor.System.Services.InstalledApps;

public sealed partial class InstalledAppSizeCache
{
    private const int CancellationCheckInterval = 4096;

    private static readonly EnumerationOptions walkOptions = new() {
        RecurseSubdirectories = true,
        IgnoreInaccessible    = true,
        AttributesToSkip      = 0
    };

    private static bool IsLink(ref FileSystemEntry entry) => (entry.Attributes & FileAttributes.ReparsePoint) != 0;

    private static partial long? MeasureBytes(string path, CancellationToken cancellationToken)
    {
        FileSystemEnumerable<long> fileSizes = new(path, static (ref FileSystemEntry entry) => entry.Length, walkOptions) {
            ShouldIncludePredicate = static (ref FileSystemEntry entry) => !entry.IsDirectory && !IsLink(ref entry),
            ShouldRecursePredicate = static (ref FileSystemEntry entry) => !IsLink(ref entry)
        };

        long bytes   = 0;
        int  visited = 0;

        foreach (long size in fileSizes) {
            if (++visited % CancellationCheckInterval == 0 && cancellationToken.IsCancellationRequested) {
                return null;
            }

            bytes += size;
        }

        return bytes;
    }
}
#endif
