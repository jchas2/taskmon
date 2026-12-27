#if __LINUX__
using System.Text.RegularExpressions;

namespace Task.Monitor.System.Services.Health;

internal static partial class KernelReportParser
{
    private const string BadBlockKind      = "critical medium";
    private const string CpuSource         = "CPU";
    private const string FirmwareError     = "[Hardware Error]: Hardware error from APEI Generic Hardware Error Source";
    private const string FirmwareSource    = "APEI";
    private const string MemoryCgroupOom   = "Memory cgroup out of memory";
    private const string NvmeDriver        = "nvme";
    private const string NotSupportedKind  = "operation not supported";
    private const string ResetAction       = "reset";

    // Loop devices report their backing file's errors, and optical and floppy drives report a
    // missing or unreadable disc, so none of them is a failing disk.
    private static readonly string[] ignoredDevicePrefixes = ["fd", "loop", "ram", "sr", "zram"];

    internal sealed record Parsed(HealthReport Report, int? Pid);

    [GeneratedRegex(@"^(?:blk_update_request: )?(?<kind>[A-Za-z/ ]+?) error, dev (?<dev>[^,\s]+), sector ")]
    private static partial Regex BlockError();

    private static Parsed? BlockReport(Match match, DateTime timeUtc)
    {
        string kind   = match.Groups["kind"].Value;
        string device = match.Groups["dev"].Value;

        if (kind == NotSupportedKind || ignoredDevicePrefixes.Any(prefix => device.StartsWith(prefix, StringComparison.Ordinal))) {
            return null;
        }

        HealthReportCause cause = kind == BadBlockKind
            ? HealthReportCause.BadBlock
            : HealthReportCause.IoError;

        return new Parsed(new HealthReport { TimeUtc = timeUtc, Cause = cause, Driver = device }, null);
    }

    [GeneratedRegex(@"^EDAC (?:\S+ )?(?<controller>MC\d+): \d+ (?:CE|UE) ")]
    private static partial Regex EdacError();

    private static Parsed HardwareReport(string source, DateTime timeUtc) =>
        new(new HealthReport { TimeUtc = timeUtc, Cause = HealthReportCause.KernelHardwareError, Driver = source }, null);

    [GeneratedRegex(@"^INFO: task (?<comm>.+):(?<pid>\d+) blocked for more than \d+ seconds")]
    private static partial Regex HungTask();

    [GeneratedRegex(@"^mce: \[Hardware Error\]: (?:CPU (?<cpu>\d+): Machine Check|Machine check events logged)")]
    private static partial Regex MachineCheck();

    // The last " in libfoo.so[" of a fault names the file the faulting instruction was in.
    [GeneratedRegex(@" in (?<module>[^\[\s]+)\[", RegexOptions.RightToLeft)]
    private static partial Regex Module();

    [GeneratedRegex(@"^nvme nvme\d+: (?:.*\btimeout, (?<action>aborting|reset)\b|controller is down; will (?<action>reset)\b)")]
    private static partial Regex NvmeTimeout();

    [GeneratedRegex(@"^(?<scope>Memory cgroup out of memory|Out of memory): Kill(?:ed)? process (?<pid>\d+) \((?<comm>.+?)\)")]
    private static partial Regex OomKill();

    public static Parsed? Parse(string message, DateTime timeUtc)
    {
        if (UserFault().Match(message) is { Success: true } fault) {
            Match module = Module().Match(message);

            return new Parsed(new HealthReport {
                TimeUtc = timeUtc,
                Cause   = HealthReportCause.AppError,
                App     = fault.Groups["comm"].Value,
                Module  = module.Success ? module.Groups["module"].Value : string.Empty
            }, Pid(fault));
        }

        if (OomKill().Match(message) is { Success: true } oom) {
            HealthReportCause cause = oom.Groups["scope"].Value == MemoryCgroupOom
                ? HealthReportCause.MemoryLimitKill
                : HealthReportCause.OomKill;

            return new Parsed(
                new HealthReport { TimeUtc = timeUtc, Cause = cause, App = oom.Groups["comm"].Value },
                Pid(oom));
        }

        if (HungTask().Match(message) is { Success: true } hung) {
            return new Parsed(
                new HealthReport { TimeUtc = timeUtc, Cause = HealthReportCause.HangReport, App = hung.Groups["comm"].Value },
                Pid(hung));
        }

        if (BlockError().Match(message) is { Success: true } block) {
            return BlockReport(block, timeUtc);
        }

        if (NvmeTimeout().Match(message) is { Success: true } nvme) {
            HealthReportCause cause = nvme.Groups["action"].Value == ResetAction
                ? HealthReportCause.DeviceReset
                : HealthReportCause.RequestRetried;

            return new Parsed(new HealthReport { TimeUtc = timeUtc, Cause = cause, Driver = NvmeDriver }, null);
        }

        if (PcieError().Match(message) is { Success: true } pcie) {
            return HardwareReport(pcie.Groups["source"].Value, timeUtc);
        }

        if (MachineCheck().Match(message) is { Success: true } check) {
            return HardwareReport(check.Groups["cpu"].Success ? $"{CpuSource} {check.Groups["cpu"].Value}" : CpuSource, timeUtc);
        }

        if (EdacError().Match(message) is { Success: true } edac) {
            return HardwareReport($"EDAC {edac.Groups["controller"].Value}", timeUtc);
        }

        // Firmware's reports carry a sequence number first, such as "{1}".
        return message.Contains(FirmwareError, StringComparison.Ordinal)
            ? HardwareReport(FirmwareSource, timeUtc)
            : null;
    }

    [GeneratedRegex(@"^(?<source>\S+ [0-9a-f]{4}:[0-9a-f]{2}:[0-9a-f]{2}\.[0-7]): PCIe Bus Error: severity=")]
    private static partial Regex PcieError();

    private static int? Pid(Match match) =>
        int.TryParse(match.Groups["pid"].ValueSpan, out int pid) ? pid : null;

    // x86 segfaults and traps, and arm64's unhandled exceptions.
    [GeneratedRegex(@"^(?:traps: )?(?<comm>.+)\[(?<pid>\d+)\]:? (?:segfault at |general protection fault |trap |unhandled )")]
    private static partial Regex UserFault();
}
#endif
