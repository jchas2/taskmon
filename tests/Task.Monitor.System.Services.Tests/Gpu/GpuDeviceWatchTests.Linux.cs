#if __LINUX__
using Task.Monitor.System.Services.Gpu;

namespace Task.Monitor.System.Services.Tests.Gpu;

public sealed class GpuDeviceWatchTests : IDisposable
{
    private const string Addresses     = "\t0\t0\t0\t0\t0\t0\t0\t0\t0\t0\t0\t0\t0\t0\t";
    private const string Bridge        = "0000\t80868a14\t0" + Addresses + "\n";
    private const string DiscreteGpu   = "0300\t1002744c\t10" + Addresses + "amdgpu\n";
    private const string DriverlessGpu = "0300\t1002744c\t10" + Addresses + "\n";
    private const string IntegratedGpu = "0010\t80868a53\tb7" + Addresses + "i915\n";
    private const int    MinimumDelay  = 500;

    private readonly string drm;
    private readonly string pciDevices;
    private readonly string root = Directory.CreateTempSubdirectory("taskmon-gpuwatch-").FullName;

    public GpuDeviceWatchTests()
    {
        drm        = Path.Combine(root, "drm");
        pciDevices = Path.Combine(root, "devices");

        File.WriteAllText(pciDevices, Bridge + IntegratedGpu);
        AddDrmEntry("card1");
        AddDrmEntry("renderD128");
    }

    private void AddDrmEntry(string name) => Directory.CreateDirectory(Path.Combine(drm, name));

    private GpuDeviceWatch CreateScannedWatch()
    {
        GpuDeviceWatch watch = new(pciDevices, drm);
        watch.MarkScanned();

        return watch;
    }

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public void GpuService_Scans_Again_When_A_Device_Appears()
    {
        ServiceController controller = new() { Delay = MinimumDelay };
        using SnapshotRecorder snapshots = new(controller);

        controller.AddService(new GpuService { Delay = MinimumDelay, DeviceWatch = new GpuDeviceWatch(pciDevices, drm) });
        controller.Start();

        try {
            GpuSpecs? before = snapshots.WaitForUpdates(snapshot => snapshot.Gpu, count: 3)?.Gpu?.Specs;

            Assert.NotNull(before);
            Assert.Same(before, controller.GetLatestInfo<GpuInfo>()?.Specs);

            File.AppendAllText(pciDevices, DiscreteGpu);

            GpuSpecs? after = snapshots.WaitFor(snapshot => snapshot.Gpu is { } gpu && gpu.Specs != before)?.Gpu?.Specs;

            Assert.NotNull(after);
            Assert.NotSame(before, after);
        }
        finally {
            controller.Stop();
        }
    }

    [Fact]
    public void HasChanged_Is_False_For_A_Change_That_Did_Not_Last()
    {
        GpuDeviceWatch watch = CreateScannedWatch();

        File.AppendAllText(pciDevices, DiscreteGpu);
        Assert.False(watch.HasChanged());

        File.WriteAllText(pciDevices, Bridge + IntegratedGpu);
        Assert.False(watch.HasChanged());
        Assert.False(watch.HasChanged());
    }

    [Fact]
    public void HasChanged_Is_False_When_A_Monitor_Is_Connected()
    {
        GpuDeviceWatch watch = CreateScannedWatch();

        AddDrmEntry("card1-DP-6");

        Assert.False(watch.HasChanged());
        Assert.False(watch.HasChanged());
    }

    [Fact]
    public void HasChanged_Is_False_When_Only_Interrupts_And_Addresses_Change()
    {
        GpuDeviceWatch watch = CreateScannedWatch();

        File.WriteAllText(
            pciDevices,
            (Bridge + IntegratedGpu)
                .Replace("\tb7\t0\t", "\tc1\t80000004\t", StringComparison.Ordinal));

        Assert.False(watch.HasChanged());
        Assert.False(watch.HasChanged());
    }

    [Fact]
    public void HasChanged_Is_False_When_The_Sources_Are_Missing()
    {
        GpuDeviceWatch watch = new(Path.Combine(root, "missing"), Path.Combine(root, "missing-drm"));
        watch.MarkScanned();

        Assert.False(watch.HasChanged());
        Assert.False(watch.HasChanged());
    }

    [Fact]
    public void HasChanged_Is_True_Once_A_New_Device_Has_Settled()
    {
        GpuDeviceWatch watch = CreateScannedWatch();

        File.AppendAllText(pciDevices, DiscreteGpu);

        Assert.False(watch.HasChanged());
        Assert.True(watch.HasChanged());

        watch.MarkScanned();
        Assert.False(watch.HasChanged());
    }

    [Fact]
    public void HasChanged_Is_True_When_A_Card_Off_PCI_Appears()
    {
        GpuDeviceWatch watch = CreateScannedWatch();

        AddDrmEntry("card2");

        Assert.False(watch.HasChanged());
        Assert.True(watch.HasChanged());
    }

    [Fact]
    public void HasChanged_Is_True_When_A_Device_Is_Removed()
    {
        GpuDeviceWatch watch = CreateScannedWatch();

        File.WriteAllText(pciDevices, Bridge);

        Assert.False(watch.HasChanged());
        Assert.True(watch.HasChanged());
    }

    [Fact]
    public void HasChanged_Is_True_When_A_Driver_Loads_Late()
    {
        File.WriteAllText(pciDevices, Bridge + DriverlessGpu);

        GpuDeviceWatch watch = CreateScannedWatch();

        File.WriteAllText(pciDevices, Bridge + DiscreteGpu);

        Assert.False(watch.HasChanged());
        Assert.True(watch.HasChanged());
    }
}
#endif
