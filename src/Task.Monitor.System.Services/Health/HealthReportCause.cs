namespace Task.Monitor.System.Services.Health;

public enum HealthReportCause
{
    // Windows event log records. On Linux the kernel's messages give AppError (a segfault or trap),
    // BadBlock, DeviceReset (an NVMe controller reset) and RequestRetried (an aborted NVMe request),
    // and the journal's boot list gives UnexpectedRestart.
    AppError,
    AppHang,
    BadBlock,
    DeviceReset,
    HardwareError,
    PagingError,
    RequestRetried,
    UnexpectedRestart,
    VirtualMemoryLow,

    // macOS diagnostic reports. On Linux systemd-coredump and apport give CrashReport, and the
    // kernel's hung task messages give HangReport.
    CpuLimitReport,
    CrashReport,
    DiskWriteLimitReport,
    HangReport,
    JetsamReport,
    SpinReport,

    // Linux kernel messages and journal records.
    IoError,
    KernelHardwareError,
    MemoryLimitKill,
    OomKill
}
