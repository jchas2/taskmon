#if __WIN32__
namespace Task.Monitor.System.Services.DiskSpace;

public static partial class ScanRootProvider
{
    internal static bool IsHidden(string rootPath) => false;
}
#endif
