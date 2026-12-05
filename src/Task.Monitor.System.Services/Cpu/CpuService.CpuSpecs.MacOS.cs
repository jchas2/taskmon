#if __APPLE__
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using Task.Monitor.Interop.Mach;
using Task.Monitor.System.Native;

namespace Task.Monitor.System.Services.Cpu;

public partial class CpuService
{
    private static uint FindPmgrEntry()
    {
        nint matching = IOKit.IOServiceMatching("AppleARMIODevice");
        int  result   = IOKit.IOServiceGetMatchingServices(0, matching, out nint iteratorRef);
        
        using IOObjectScope iterator = new(iteratorRef);

        if (result != 0 || iterator.IsNull) {
            return 0;
        }

        uint pmgrEntry = 0;
        byte[] name    = new byte[128];

        uint entry;

        while ((entry = IOKit.IOIteratorNext(iterator)) != 0) {
            if (IOKit.IORegistryEntryGetName(entry, name) == 0) {
                int len = Array.IndexOf(name, (byte)0);
                
                len = len < 0 
                    ? name.Length 
                    : len;

                if (Encoding.ASCII.GetString(name, 0, len) == "pmgr") {
                    pmgrEntry = entry;
                    break;
                }
            }

            IOKit.IOObjectRelease(entry);
        }

        return pmgrEntry;
    }

    private static string GetCpuNameInternal() =>
        Sysctl.GetString("machdep.cpu.brand_string") ?? string.Empty;

    private static double MaxDvfsFrequencyMhz(Dictionary<string, nint> props, string key)
    {
        // A DVFS table is an array of 8-byte entries whose first uint32 is the frequency. M1-M4
        // encode it in Hz, M5+ in kHz; the largest entry is the cluster's max clock (in MHz).
        if (!props.TryGetValue(key, out nint data) || data == IntPtr.Zero) {
            return 0;
        }

        long length  = CoreFoundation.CFDataGetLength(data);
        nint bytes   = CoreFoundation.CFDataGetBytePtr(data);

        if (length < 8 || bytes == IntPtr.Zero) {
            return 0;
        }

        double maxMhz = 0;

        for (long offset = 0; offset + 8 <= length; offset += 8) {
            uint freq = unchecked((uint)Marshal.ReadInt32(bytes, (int)offset));
            double mhz;

            if (freq >= 100_000_000) {
                mhz = freq / 1_000_000.0;   // Hz -> MHz (M1-M4)
            }
            else if (freq >= 100_000) {
                mhz = freq / 1_000.0;       // kHz -> MHz (M5+)
            }
            else {
                continue;
            }

            if (mhz > maxMhz) {
                maxMhz = mhz;
            }
        }

        return maxMhz;
    }

    private void OnStartCpuSpecs(ref CpuSpecs specs)
    {
        specs.CpuCores   = (ulong)Environment.ProcessorCount;
        specs.CpuSockets = 1;
        specs.CpuName    = GetCpuNameInternal();
        
        specs.CpuVirtualizationFirmwareEnabled = false; // Windows only.

        PopulatePerfLevelCores(ref specs);
        PopulateCpuFrequency(ref specs);
        PopulateCpuCaches(ref specs);
    }

    private static void PopulateCpuCaches(ref CpuSpecs specs)
    {
        if (Sysctl.TryGetInt64("hw.l1dcachesize", out long l1) && l1 > 0) {
            specs.CpuL1CacheBytes = (ulong)l1;
        }

        if (Sysctl.TryGetInt64("hw.l2cachesize", out long l2) && l2 > 0) {
            specs.CpuL2CacheBytes = (ulong)l2;
        }

        // Level 3 is usually 0 on Apple silicon.
        if (Sysctl.TryGetInt64("hw.l3cachesize", out long l3) && l3 > 0) {
            specs.CpuL3CacheBytes = (ulong)l3;
        }
    }

    private static void PopulateCpuFrequency(ref CpuSpecs specs)
    {
        using IOObjectScope pmgr = new(FindPmgrEntry());

        if (pmgr.IsNull) {
            Trace.WriteLine($"{nameof(CpuService)}: IOKit AppleARMIODevice pmgr NOT FOUND, core frequencies unknown");
            return;
        }

        int result = IOKit.IORegistryEntryCreateCFProperties(
            pmgr,
            out IntPtr propertiesRef,
            IntPtr.Zero,
            0);

        using CFScope properties = new(propertiesRef);

        if (result != 0 || properties.IsNull) {
            Trace.WriteLine(
                $"{nameof(CpuService)}: IOKit pmgr properties FAILED {ErrorCodes.DescribeKernReturn(result)}, core frequencies unknown");

            return;
        }

        Dictionary<string, nint> props = CFConvert.ToDictionary(properties);

        specs.CpuPerformanceFrequency = MaxDvfsFrequencyMhz(props, "voltage-states5-sram");
        specs.CpuEfficiencyFrequency  = MaxDvfsFrequencyMhz(props, "voltage-states1-sram");

        if (specs.CpuEfficiencyFrequency == 0) {
            specs.CpuEfficiencyFrequency = MaxDvfsFrequencyMhz(props, "voltage-states9-sram");
        }

        specs.CpuSuperFrequency = MaxDvfsFrequencyMhz(props, "voltage-states22-sram");

        if (specs.CpuSuperFrequency == 0) {
            specs.CpuSuperFrequency = MaxDvfsFrequencyMhz(props, "voltage-states23-sram");
        }

        specs.CpuFrequency = Math.Max(
            specs.CpuPerformanceFrequency,
            Math.Max(specs.CpuEfficiencyFrequency, specs.CpuSuperFrequency));
    }

    private static void PopulatePerfLevelCores(ref CpuSpecs specs)
    {
        specs.CpuPerformanceCores = 0;
        specs.CpuEfficiencyCores  = 0;
        specs.CpuSuperCores       = 0;

        if (!Sysctl.TryGetInt32("hw.nperflevels", out int nperflevels) || nperflevels <= 0) {
            if (Sysctl.TryGetInt32("hw.perflevel0.logicalcpu", out int pCount)) {
                specs.CpuPerformanceCores = (ulong)pCount;
            }

            if (Sysctl.TryGetInt32("hw.perflevel1.logicalcpu", out int eCount)) {
                specs.CpuEfficiencyCores = (ulong)eCount;
            }

            return;
        }

        for (int i = 0; i < nperflevels; i++) {
            string? name = Sysctl.GetString($"hw.perflevel{i}.name");

            if (string.IsNullOrEmpty(name) ||
                !Sysctl.TryGetInt32($"hw.perflevel{i}.logicalcpu", out int count)) {
                continue;
            }

            if (name.StartsWith("Super", StringComparison.Ordinal)) {
                specs.CpuSuperCores += (ulong)count;
            }
            else if (name.StartsWith("Efficiency", StringComparison.Ordinal)) {
                specs.CpuEfficiencyCores += (ulong)count;
            }
            else {
                specs.CpuPerformanceCores += (ulong)count;
            }
        }
    }
}
#endif
