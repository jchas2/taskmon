#if __UNIX__
namespace Task.Monitor.System;

public static partial class SystemInfo
{
    // Irix mode, as in top: a process saturating one core reads 100%.
    private static bool GetCpuHighCoreUsageInternal(double processUsagePercent) =>
        processUsagePercent >= 100.0;
}
#endif
