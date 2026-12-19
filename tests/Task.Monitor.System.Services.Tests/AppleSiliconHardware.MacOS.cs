#if __APPLE__
using System.Runtime.InteropServices;
using Task.Monitor.System.Native;

namespace Task.Monitor.System.Services.Tests;

// CI runs on Apple Silicon virtual machines, which have no CLPC, Neural Engine or Energy Model reports.
internal static class AppleSiliconHardware
{
    public const string SkipReason = "Needs Apple Silicon hardware, not a virtual machine";

    public static bool IsPresent { get; } =
        RuntimeInformation.ProcessArchitecture == Architecture.Arm64 && !IsVirtualMachine();

    private static bool IsVirtualMachine() =>
        (Sysctl.TryGetInt32("kern.hv_vmm_present", out int vmm) && vmm == 1)
        || (Sysctl.GetString("hw.model")?.StartsWith("VirtualMac", StringComparison.Ordinal) ?? false);
}
#endif
