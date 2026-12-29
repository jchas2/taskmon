#if __LINUX__
using System.Runtime.InteropServices;
using Task.Monitor.Interop.Linux;
using Task.Monitor.System.Native;

namespace Task.Monitor.System.Tests.Native;

public sealed class NvmlLibraryTests
{
    [Fact]
    public void AddProcessSamples_Keeps_A_Higher_Share_Another_Source_Found()
    {
        Nvml.ProcessUtilizationSample[] samples = [new() { Pid = 100, TimeStamp = 10, SmUtil = 10 }];

        Dictionary<int, double> fractions = new() { [100] = 0.5 };
        ulong                   lastSeen  = 0;

        NvmlLibrary.AddProcessSamples(samples, ref lastSeen, fractions);

        Assert.Equal(0.5, fractions[100]);
    }

    [Fact]
    public void AddProcessSamples_Keeps_Each_Process_Busiest_Engine_And_The_Newest_Time()
    {
        Nvml.ProcessUtilizationSample[] samples = [
            new() { Pid = 100, TimeStamp = 10, SmUtil = 20, EncUtil = 45 },
            new() { Pid = 100, TimeStamp = 12, SmUtil = 30 },
            new() { Pid = 200, TimeStamp = 11, DecUtil = 80 }
        ];

        Dictionary<int, double> fractions = [];
        ulong                   lastSeen  = 0;

        NvmlLibrary.AddProcessSamples(samples, ref lastSeen, fractions);

        Assert.Equal(0.45, fractions[100], 3);
        Assert.Equal(0.80, fractions[200], 3);
        Assert.Equal(12ul, lastSeen);
    }

    [Fact]
    public void AddProcessSamples_Skips_Samples_Already_Seen()
    {
        Nvml.ProcessUtilizationSample[] samples = [new() { Pid = 100, TimeStamp = 10, SmUtil = 50 }];

        Dictionary<int, double> fractions = [];
        ulong                   lastSeen  = 10;

        NvmlLibrary.AddProcessSamples(samples, ref lastSeen, fractions);

        Assert.Empty(fractions);
        Assert.Equal(10ul, lastSeen);
    }

    [SkippableFact]
    public void Initialize_Reports_A_Machine_Without_The_Nvidia_Driver()
    {
        if (NativeLibrary.TryLoad(Nvml.LibNvidiaMl, out nint library)) {
            NativeLibrary.Free(library);
        }

        Skip.If(library != nint.Zero, $"{Nvml.LibNvidiaMl} is installed.");

        Assert.False(NvmlLibrary.Initialize(out string diagnostic));
        Assert.StartsWith("NOT FOUND", diagnostic, StringComparison.Ordinal);
    }

    // nvml.h lays these out for the 64-bit driver; a wrong size makes NVML write past the buffer.
    [Fact]
    public unsafe void The_Structs_Match_Nvml_H()
    {
        Assert.Equal(24, sizeof(Nvml.Memory));
        Assert.Equal(68, sizeof(Nvml.PciInfo));
        Assert.Equal(32, sizeof(Nvml.ProcessUtilizationSample));
        Assert.Equal(8, sizeof(Nvml.Utilization));
    }
}
#endif
