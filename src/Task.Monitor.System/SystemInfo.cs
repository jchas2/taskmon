namespace Task.Monitor.System;

public static partial class SystemInfo
{
    public static bool GetCpuHighCoreUsage(double processUsagePercent) => GetCpuHighCoreUsageInternal(processUsagePercent);

    public static string GetOsVersion() => GetOsVersionInternal();

    // The root of the volume the OS runs from: C:\ on Windows, / on macOS and Linux.
    public static string GetSystemRoot() => GetSystemRootInternal();

    public static bool IsRunningAsRoot() => IsRunningAsRootInternal();
}
