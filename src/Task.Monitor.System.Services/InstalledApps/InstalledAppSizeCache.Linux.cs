#if __LINUX__
namespace Task.Monitor.System.Services.InstalledApps;

public sealed partial class InstalledAppSizeCache
{
    // TODO: Linux - walk the install location, or take the package manager's installed size.
    private static partial long? MeasureBytes(string path, CancellationToken cancellationToken) => null;
}
#endif
