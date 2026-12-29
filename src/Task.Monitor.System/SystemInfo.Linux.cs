#if __LINUX__
using System.Runtime.InteropServices;

namespace Task.Monitor.System;

public static partial class SystemInfo
{
    private const string KernelReleasePath = "/proc/sys/kernel/osrelease";

    public static string? GetKernelRelease()
    {
        try {
            // The kernel's full version, such as 6.14.0-15-generic.
            // Environment.OSVersion keeps only its numbers.
            return File.ReadAllText(KernelReleasePath).Trim() is { Length: > 0 } release ? release : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            return null;
        }
    }

    private static string GetOsVersionInternal() => RuntimeInformation.OSDescription;

    private static string GetSystemRootInternal() => "/";

    private static bool IsRunningAsRootInternal() => Environment.IsPrivilegedProcess;
}
#endif
