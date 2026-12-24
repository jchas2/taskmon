#if __LINUX__
using System.Text;
using Task.Monitor.System.Services.Common;
using Task.Monitor.System.Services.Gpu;
using Xunit.Abstractions;

namespace Task.Monitor.System.Services.Tests.Gpu;

public sealed class DrmClientTests(ITestOutputHelper output)
{
    private const int MinimumDelay = 500;

    private const string AmdGpu = """
        pos:	0
        flags:	02100002
        drm-driver:	amdgpu
        drm-client-id:	12
        drm-pdev:	0000:03:00.0
        drm-memory-vram:	524288 KiB
        drm-memory-gtt:	2048 KiB
        drm-memory-cpu:	0 KiB
        drm-engine-gfx:	900000 ns
        drm-engine-dec:	0 ns
        """;

    private const string I915 = """
        drm-driver:	i915
        drm-client-id:	35
        drm-pdev:	0000:00:02.0
        drm-total-system0:	190920 KiB
        drm-shared-system0:	48 MiB
        drm-resident-system0:	173888 KiB
        drm-resident-stolen-system0:	1 MiB
        drm-engine-render:	59646025800 ns
        drm-engine-copy:	0 ns
        drm-engine-video:	0 ns
        drm-engine-capacity-video:	2
        """;

    private const string Xe = """
        drm-driver:	xe
        drm-client-id:	7
        drm-pdev:	0000:00:02.0
        drm-resident-vram0:	4096
        drm-cycles-rcs:	28257900
        drm-total-cycles-rcs:	7655183225
        drm-engine-capacity-vcs:	2
        """;

    [Fact]
    public void EngineFraction_Divides_Busy_Cycles_By_The_Gpu_Cycles_When_The_Driver_Counts_Cycles()
    {
        DrmEngineCounter before = new(
            Nanoseconds: 0,
            Cycles: 100,
            TotalCycles: 1_000,
            Capacity: 0);

        DrmEngineCounter after  = new(
            Nanoseconds: 0,
            Cycles: 350,
            TotalCycles: 2_000,
            Capacity: 0);

        Assert.Equal(0.25, GpuService.EngineFraction(before, after, elapsedNanoseconds: 1_000_000_000));
    }

    [Fact]
    public void EngineFraction_Is_Zero_When_A_Counter_Went_Back() =>
        Assert.Equal(0.0, GpuService.EngineFraction(new(
            500,
            0,
            0,
            1), new(
                100,
                0,
                0,
                1), elapsedNanoseconds: 1_000_000_000));

    [Fact]
    public void EngineFraction_Shares_A_Class_Busy_Time_Across_Its_Engines()
    {
        DrmEngineCounter before = new(
            Nanoseconds: 0,
            Cycles: 0,
            TotalCycles: 0,
            Capacity: 2);

        DrmEngineCounter after  = before with { Nanoseconds = 1_000_000_000 };

        Assert.Equal(0.5, GpuService.EngineFraction(before, after, elapsedNanoseconds: 1_000_000_000));
    }

    // Panfrost and msm give busy cycles with busy time but not the GPU's total cycles.
    [Fact]
    public void EngineFraction_Uses_Busy_Time_When_Cycles_Have_No_Total()
    {
        DrmEngineCounter before = new(
            Nanoseconds: 0,
            Cycles: 0,
            TotalCycles: 0,
            Capacity: 0);

        DrmEngineCounter after  = new(
            Nanoseconds: 250_000_000,
            Cycles: 90_000_000,
            TotalCycles: 0,
            Capacity: 0);

        Assert.Equal(0.25, GpuService.EngineFraction(before, after, elapsedNanoseconds: 1_000_000_000));
    }

    [SkippableFact]
    public void FindDrmFds_Finds_A_Render_Node_This_Process_Opened()
    {
        string? node = Directory.Exists("/dev/dri") ? Directory.GetFiles("/dev/dri", "renderD*").Order().FirstOrDefault() : null;

        Skip.If(node == null, "This machine has no render node.");

        using FileStream render = new(node!, FileMode.Open, FileAccess.ReadWrite);
        string[]         fds    = GpuService.FindDrmFds(Environment.ProcessId);

        Assert.Contains(fds, path => path.StartsWith($"/proc/{Environment.ProcessId}/fdinfo/", StringComparison.Ordinal));

        DrmFdInfo? info = fds.Select(path => GpuService.ParseFdInfo(File.ReadAllBytes(path))).FirstOrDefault(info => info != null);

        output.WriteLine($"{fds.Length} DRM fds, client {info?.ClientId} on {info?.Device}");
    }

    [Fact]
    public void FindDrmFds_Is_Empty_For_A_Process_That_Has_Gone() =>
        Assert.Empty(GpuService.FindDrmFds(int.MaxValue));

    private static DrmFdInfo Parse(string text) =>
        Assert.IsType<DrmFdInfo>(GpuService.ParseFdInfo(Encoding.UTF8.GetBytes(text.ReplaceLineEndings("\n"))));

    [Theory]
    [InlineData(0x10DE, 0x01, 0L, "Discrete")]
    [InlineData(0x8086, 0x00, 0L, "Integrated")]
    [InlineData(0x8086, 0x03, 0L, "Discrete")]
    [InlineData(0x1002, 0x03, 8L << 30, "Discrete")]
    [InlineData(0x1002, 0x05, 256L << 20, "Integrated")]
    [InlineData(0x1AF4, 0x00, 0L, "Virtual")]
    [InlineData(0x1A03, 0x02, 0L, "N/A")]
    public void ParseAdapterType_Reads_The_Vendor_And_Where_The_Gpu_Sits(
        int    vendorId,
        int    bus,
        long   vram,
        string expected) =>
        Assert.Equal(expected, GpuService.ParseAdapterType((uint)vendorId, new PciAddress(
            0,
            (uint)bus,
            0,
            0), vram));

    [Fact]
    public void ParseAdapterType_Takes_A_Gpu_Off_Pci_As_Integrated() =>
        Assert.Equal("Integrated", GpuService.ParseAdapterType(0, null, 0));

    [Theory]
    [InlineData("pos:\t0\nflags:\t02100002\nmnt_id:\t15\n")]
    [InlineData("drm-driver:\tnvidia\ndrm-pdev:\t0000:01:00.0\n")]
    [InlineData("drm-driver:\ti915\ndrm-client-id:\t3\n")]
    public void ParseFdInfo_Is_Null_For_A_File_That_Is_Not_A_Drm_Client(string text) =>
        Assert.Null(GpuService.ParseFdInfo(Encoding.UTF8.GetBytes(text)));

    [Fact]
    public void ParseFdInfo_Reads_Amdgpu_Engines_And_The_Older_Memory_Keys()
    {
        DrmFdInfo info = Parse(AmdGpu);

        Assert.Equal("0000:03:00.0", info.Device);
        Assert.Equal(12, info.ClientId);

        Assert.Equal(new DrmEngineCounter(
            900_000,
            0,
            0,
            0), info.Engines["gfx"]);

        Assert.Equal(524288L * 1024, info.DedicatedBytes);
        Assert.Equal(2048L * 1024, info.SharedBytes);
    }

    [Fact]
    public void ParseFdInfo_Reads_I915_Resident_Memory_And_Engine_Capacity()
    {
        DrmFdInfo info = Parse(I915);

        Assert.Equal(["copy", "render", "video"], info.Engines.Keys.Order());

        Assert.Equal(new DrmEngineCounter(
            0,
            0,
            0,
            2), info.Engines["video"]);

        Assert.Equal(59_646_025_800, info.Engines["render"].Nanoseconds);
        Assert.Equal(173888L * 1024, info.SharedBytes);
        Assert.Equal(1L << 20, info.DedicatedBytes);
    }

    [Fact]
    public void ParseFdInfo_Reads_Xe_Cycle_Counters()
    {
        DrmFdInfo info = Parse(Xe);

        Assert.Equal(new DrmEngineCounter(
            0,
            28_257_900,
            7_655_183_225,
            0), info.Engines["rcs"]);

        Assert.Equal(new DrmEngineCounter(
            0,
            0,
            0,
            2), info.Engines["vcs"]);

        Assert.Equal(4096, info.DedicatedBytes);
    }

    [Fact]
    public void The_Gpus_On_This_Machine_Are_Listed_With_Their_Usage()
    {
        ServiceController controller = new() { Delay = MinimumDelay };
        using SnapshotRecorder snapshots = new(controller);

        controller.AddService(new GpuService { Delay = MinimumDelay });
        controller.Start();

        SystemSnapshot? latest = snapshots.WaitForUpdates(snapshot => snapshot.Gpu, count: 3);
        controller.Stop();

        GpuInfo gpu = Assert.IsType<GpuInfo>(latest?.Gpu);

        foreach (GpuDevice device in gpu.Specs.Devices) {
            output.WriteLine(
                $"adapter {device.Index} luid {device.AdapterLuid:X}: {device.Vendor} | {device.Description} | " +
                $"{device.VendorId:X4}:{device.DeviceId:X4} sub {device.SubSysId:X8} rev {device.Revision:X2} | {device.AdapterType} | " +
                $"dedicated {device.DedicatedVideoMemory} shared {device.SharedSystemMemory} | driver {device.DriverVersion}");
        }

        foreach (GpuDeviceMetrics device in gpu.Metrics.Devices) {
            output.WriteLine(
                $"metrics {device.Index}: {device.GpuPercentTime:P1}, dedicated {device.AvailableGpuMemory}/{device.TotalGpuMemory}, " +
                $"shared {device.AvailableSharedGpuMemory}/{device.TotalSharedGpuMemory}");
        }

        output.WriteLine($"{gpu.Metrics.ProcessPercentTime.Count} processes using a GPU");

        Assert.Equal(gpu.Specs.Devices.Select(device => device.AdapterLuid), gpu.Metrics.Devices.Select(device => device.AdapterLuid));
        Assert.Equal(gpu.Specs.Devices.Count, gpu.Specs.Devices.Select(device => device.AdapterLuid).Distinct().Count());
        Assert.All(gpu.Metrics.ProcessPercentTime.Values, fraction => Assert.InRange(fraction, 0.0, 1.0));
    }

    [Theory]
    [InlineData("card0", true, 0L)]
    [InlineData("card12", true, 12L)]
    [InlineData("card1-eDP-1", false, 0L)]
    [InlineData("renderD128", false, 0L)]
    [InlineData("card", false, 0L)]
    public void TryParseCardNumber_Takes_Only_The_Cards(string name, bool expected, long cardNumber)
    {
        Assert.Equal(expected, GpuService.TryParseCardNumber(name, out long parsed));
        Assert.Equal(cardNumber, parsed);
    }
}
#endif
