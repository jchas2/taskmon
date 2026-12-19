#if __APPLE__
using Task.Monitor.Interop.Mach;

namespace Task.Monitor.System.Services.DiskSpace;

public static partial class ScanRootProvider
{
    internal static bool IsHidden(string rootPath) =>
        Libc.statfs(rootPath, out Libc.StatFs stats) == 0 && (stats.f_flags & Libc.MNT_DONTBROWSE) != 0;
}
#endif
