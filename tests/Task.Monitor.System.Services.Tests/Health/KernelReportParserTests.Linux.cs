#if __LINUX__
using Task.Monitor.System.Services.Health;

namespace Task.Monitor.System.Services.Tests.Health;

public sealed class KernelReportParserTests
{
    private static readonly DateTime timeUtc = new(
        2026,
        12,
        27,
        1,
        2,
        3,
        DateTimeKind.Utc);

    [Theory]
    [InlineData("critical medium error, dev sda, sector 1234 op 0x0:(READ) flags 0x0 phys_seg 1 prio class 2", HealthReportCause.BadBlock, "sda")]
    [InlineData("I/O error, dev nvme0n1, sector 5678 op 0x1:(WRITE) flags 0x800 phys_seg 1 prio class 2", HealthReportCause.IoError, "nvme0n1")]
    [InlineData("blk_update_request: I/O error, dev sdb, sector 2048 op 0x0:(READ) flags 0x80700 phys_seg 1 prio class 0", HealthReportCause.IoError, "sdb")]
    [InlineData("timeout error, dev sdc, sector 0 op 0x0:(READ) flags 0x0 phys_seg 1 prio class 0", HealthReportCause.IoError, "sdc")]
    [InlineData("nvme nvme0: I/O tag 512 (0200) opcode 0x2 (I/O Cmd) QID 3 timeout, aborting req_op:READ(0) size:4096", HealthReportCause.RequestRetried, "nvme")]
    [InlineData("nvme nvme0: I/O 512 QID 3 timeout, aborting", HealthReportCause.RequestRetried, "nvme")]
    [InlineData("nvme nvme1: I/O tag 12 (100c) opcode 0x1 (I/O Cmd) QID 2 timeout, reset controller", HealthReportCause.DeviceReset, "nvme")]
    [InlineData("nvme nvme0: controller is down; will reset: CSTS=0xffffffff, PCI_STATUS=0xffff", HealthReportCause.DeviceReset, "nvme")]
    [InlineData("brcmfmac 0000:e5:00.0: PCIe Bus Error: severity=Uncorrectable (Non-Fatal)", HealthReportCause.KernelHardwareError, "brcmfmac 0000:e5:00.0")]
    [InlineData("pcieport 0000:00:1c.0: PCIe Bus Error: severity=Corrected, type=Physical Layer, (Receiver ID)", HealthReportCause.KernelHardwareError, "pcieport 0000:00:1c.0")]
    [InlineData("mce: [Hardware Error]: CPU 2: Machine Check: 0 Bank 7: be00000000800400", HealthReportCause.KernelHardwareError, "CPU 2")]
    [InlineData("mce: [Hardware Error]: Machine check events logged", HealthReportCause.KernelHardwareError, "CPU")]
    [InlineData("{1}[Hardware Error]: Hardware error from APEI Generic Hardware Error Source: 0", HealthReportCause.KernelHardwareError, "APEI")]
    [InlineData("EDAC MC0: 1 CE memory read error on CPU_SrcID#0_Ha#0_Chan#0_DIMM#0 (channel:0 slot:0 page:0x12345 offset:0x0 grain:32 syndrome:0x0)", HealthReportCause.KernelHardwareError, "EDAC MC0")]
    [InlineData("EDAC skx MC1: 1 UE memory read error on CPU_SrcID#1_MC#0_Chan#1_DIMM#0", HealthReportCause.KernelHardwareError, "EDAC MC1")]
    public void A_Device_Error_Names_Its_Source(string message, HealthReportCause cause, string driver)
    {
        KernelReportParser.Parsed parsed = Parse(message);

        Assert.Equal(cause, parsed.Report.Cause);
        Assert.Equal(driver, parsed.Report.Driver);
        Assert.Null(parsed.Pid);
    }

    [Theory]
    [InlineData("gnome-shell[2345]: segfault at 8 ip 00007f3b2c1a4d5e sp 00007ffd9c3e1a40 error 4 in libmutter-14.so.0.0.0[7f3b2c0e5000+1a4000] likely on CPU 1 (core 1, socket 0)", "gnome-shell", "libmutter-14.so.0.0.0", 2345)]
    [InlineData("Isolated Web Co[8812]: segfault at 0 ip 00007f1e2a3b4c5d sp 00007f1e1a2b3c40 error 6 in libxul.so[7f1e20000000+5e00000]", "Isolated Web Co", "libxul.so", 8812)]
    [InlineData("traps: python3[4321] general protection fault ip:7f1c2d3e4f50 sp:7ffe12345678 error:0 in libc.so.6[7f1c2d200000+195000]", "python3", "libc.so.6", 4321)]
    [InlineData("traps: crashme[777] trap invalid opcode ip:401136 sp:7ffd5e0f9b40 error:0 in crashme[401000+1000]", "crashme", "crashme", 777)]
    [InlineData("app[1234]: unhandled exception: DABT (lower EL), ESR 0x0000000092000006, level 2 translation fault in libc.so.6[ffff8e3f0000+1a0000]", "app", "libc.so.6", 1234)]
    [InlineData("a.out[99]: segfault at 0 ip 0000000000401126 sp 00007ffc1b2c3d40 error 6", "a.out", "", 99)]
    public void A_Fault_Is_An_App_Crash_In_Its_Module(
        string message,
        string app,
        string module,
        int    pid)
    {
        KernelReportParser.Parsed parsed = Parse(message);

        Assert.Equal(HealthReportCause.AppError, parsed.Report.Cause);
        Assert.Equal(app, parsed.Report.App);
        Assert.Equal(module, parsed.Report.Module);
        Assert.Equal(pid, parsed.Pid);
        Assert.Equal(timeUtc, parsed.Report.TimeUtc);
    }

    [Theory]
    [InlineData("Out of memory: Killed process 4321 (firefox) total-vm:12345678kB, anon-rss:8765432kB, file-rss:0kB, shmem-rss:0kB, UID:1000 pgtables:23456kB oom_score_adj:0", HealthReportCause.OomKill, "firefox", 4321)]
    [InlineData("Out of memory: Kill process 4321 (chrome) score 812 or sacrifice child", HealthReportCause.OomKill, "chrome", 4321)]
    [InlineData("Memory cgroup out of memory: Killed process 555 (python3) total-vm:2345678kB, anon-rss:1048576kB, file-rss:0kB, shmem-rss:0kB, UID:0 pgtables:4096kB oom_score_adj:0", HealthReportCause.MemoryLimitKill, "python3", 555)]
    [InlineData("INFO: task kworker/u16:2:123 blocked for more than 122 seconds.", HealthReportCause.HangReport, "kworker/u16:2", 123)]
    public void A_Kill_Or_Hang_Names_The_Process(
        string            message,
        HealthReportCause cause,
        string            app,
        int               pid)
    {
        KernelReportParser.Parsed parsed = Parse(message);

        Assert.Equal(cause, parsed.Report.Cause);
        Assert.Equal(app, parsed.Report.App);
        Assert.Equal(pid, parsed.Pid);
    }

    [Theory]
    [InlineData("pcieport 0000:00:1c.0: AER: enabled with IRQ 127")]
    [InlineData("pcieport 0000:00:1c.0: AER: Uncorrectable (Non-Fatal) Error message received from 0000:e5:00.0")]
    [InlineData("brcmfmac 0000:e5:00.0:   [15] CmpltAbrt         | Completer   | Transaction Layer (First)")]
    [InlineData("{2}[Hardware Error]: PCIe Bus Error: severity=Corrected, type=Physical Layer")]
    [InlineData("mce: [Hardware Error]: TSC 0 ADDR 1ffff8 MISC 0 ")]
    [InlineData("operation not supported error, dev sda, sector 0 op 0x9:(WRITE_ZEROES) flags 0x8000800 phys_seg 0 prio class 0")]
    [InlineData("I/O error, dev loop5, sector 0 op 0x0:(READ) flags 0x80700 phys_seg 1 prio class 0")]
    [InlineData("I/O error, dev sr0, sector 0 op 0x0:(READ) flags 0x80700 phys_seg 1 prio class 0")]
    [InlineData("Buffer I/O error on dev sda1, logical block 0, async page read")]
    [InlineData("usb 2-1: reset high-speed USB device number 3 using xhci_hcd")]
    [InlineData("Started systemd-journald.service - Journal Service.")]
    [InlineData("")]
    public void Other_Messages_Are_Not_Reports(string message) =>
        Assert.Null(KernelReportParser.Parse(message, timeUtc));

    private static KernelReportParser.Parsed Parse(string message) =>
        KernelReportParser.Parse(message, timeUtc) ?? throw new Xunit.Sdk.XunitException($"No report from: {message}");
}
#endif
