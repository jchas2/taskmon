using Task.Monitor.System.Services.Cpu;

namespace Task.Monitor.System.Services.Tests.Cpu;

public sealed class CpuServiceTests
{
    private const int MinimumDelay = 500;

    [SkippableFact]
    public void GetCpuName_Returns_A_Name()
    {
        Skip.If(OperatingSystem.IsLinux(), "TODO: Linux - the CPU name isn't read yet (\"model name\" in /proc/cpuinfo).");

        Assert.False(string.IsNullOrWhiteSpace(CpuService.GetCpuName()));
    }

    [Fact]
    public void Published_Specs_Carry_The_Name_GetCpuName_Returns()
    {
        ServiceController controller = new() { Delay = MinimumDelay };
        using SnapshotRecorder snapshots = new(controller);

        controller.AddService(new CpuService { Delay = MinimumDelay });
        controller.Start();

        CpuInfo? cpu = snapshots.WaitFor(published => published.Cpu != null)?.Cpu;
        controller.Stop();

        Assert.NotNull(cpu);
        Assert.Equal(CpuService.GetCpuName(), cpu.Specs.CpuName);
    }

    [Fact]
    public void Should_Run_CpuSystemService()
    {
        CpuService service = new();
        service.Start();
        Thread.Sleep((int)(service.Delay * 1.5));
        service.Stop();
    }
}
