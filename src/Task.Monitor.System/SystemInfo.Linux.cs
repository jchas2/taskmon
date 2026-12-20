#if __LINUX__
using System.Runtime.InteropServices;

namespace Task.Monitor.System;

public static partial class SystemInfo
{
    // Irix mode, as in top: a process saturating one core reads 100%.
    private static bool GetCpuHighCoreUsageInternal(double processUsagePercent) =>
        processUsagePercent >= 100.0;

    // TODO: Linux - read PRETTY_NAME from /etc/os-release.
    private static string GetOsVersionInternal() => RuntimeInformation.OSDescription;

    // .NET has no system directory on Linux (Environment.SystemDirectory is empty), and the OS
    // always runs from the root mount.
    private static string GetSystemRootInternal() => "/";

    private static bool IsRunningAsRootInternal() => Environment.IsPrivilegedProcess;
}
#endif
