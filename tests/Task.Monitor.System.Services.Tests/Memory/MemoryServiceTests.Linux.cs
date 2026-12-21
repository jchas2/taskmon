#if __LINUX__
using System.Text;
using Task.Monitor.System.Services.Memory;

namespace Task.Monitor.System.Services.Tests.Memory;

public sealed partial class MemoryServiceTests
{
    // A /proc/meminfo, in part, like the development machine's: 16 GB, 4 GB of it shared memory.
    private const string MemInfoText =
        "MemTotal:       16384000 kB\n" +
        "MemFree:         1024000 kB\n" +
        "MemAvailable:    3712000 kB\n" +
        "Buffers:           26000 kB\n" +
        "Cached:          6980000 kB\n" +
        "SwapCached:        82000 kB\n" +
        "Dirty:             18000 kB\n" +
        "Writeback:          2000 kB\n" +
        "Shmem:           4145000 kB\n" +
        "SReclaimable:     267000 kB\n" +
        "SwapTotal:       4194300 kB\n" +
        "SwapFree:        1271000 kB\n" +
        "CommitLimit:    12017520 kB\n" +
        "Committed_AS:   41913528 kB\n";

    private static readonly string[] UdevLines = [
        "I:1234567",
        "E:MEMORY_ARRAY_LOCATION=System Board Or Motherboard",
        "E:MEMORY_ARRAY_NUM_DEVICES=3",
        "E:MEMORY_DEVICE_0_SIZE=8589934592",
        "E:MEMORY_DEVICE_0_FORM_FACTOR=Row Of Chips",
        "E:MEMORY_DEVICE_0_LOCATOR=ChannelA-DIMM0",
        "E:MEMORY_DEVICE_0_BANK_LOCATOR=BANK 0",
        "E:MEMORY_DEVICE_0_TYPE=LPDDR4",
        "E:MEMORY_DEVICE_0_SPEED_MTS=3733",
        "E:MEMORY_DEVICE_0_CONFIGURED_SPEED_MTS=3200",
        "E:MEMORY_DEVICE_0_MANUFACTURER=Micron",
        "E:MEMORY_DEVICE_0_PART_NUMBER=MT53E1G32D4NQ-053",
        "E:MEMORY_DEVICE_1_PRESENT=0",
        "E:MEMORY_DEVICE_1_LOCATOR=ChannelB-DIMM0",
        "E:MEMORY_DEVICE_10_SIZE=4294967296",
        "E:MEMORY_DEVICE_10_LOCATOR=ChannelK-DIMM0",
        "G:systemd"
    ];

    [Fact]
    public void Breakdown_Adds_Up_To_The_Total()
    {
        MemoryService.MemInfo         info      = ParsedMemInfo();
        MemoryService.MemoryBreakdown breakdown = MemoryService.Breakdown(info);

        Assert.Equal(info.Total, breakdown.InUse + breakdown.Modified + breakdown.Standby + breakdown.Free);
    }

    [Fact]
    public void Breakdown_Counts_Dirty_Pages_As_Modified_And_Shared_Memory_As_In_Use()
    {
        MemoryService.MemoryBreakdown breakdown = MemoryService.Breakdown(ParsedMemInfo());

        Assert.Equal(20000UL * 1024, breakdown.Modified);
        Assert.Equal(1024000UL * 1024, breakdown.Free);

        // Buffers, cache and reclaimable slab, less shared memory and the dirty pages.
        Assert.Equal((26000UL + 6980000 + 267000 - 4145000 - 20000) * 1024, breakdown.Standby);
    }

    [Fact]
    public void Breakdown_Never_Goes_Below_Zero_When_Shared_Memory_Fills_The_Cache()
    {
        MemoryService.MemInfo info = new(
            Total: 1000,
            Free: 100,
            Available: 200,
            Buffers: 0,
            Cached: 300,
            Dirty: 0,
            Writeback: 0,
            Shmem: 500,
            SReclaimable: 0,
            SwapTotal: 0,
            SwapFree: 0,
            CommitLimit: 0,
            CommittedAs: 0);

        MemoryService.MemoryBreakdown breakdown = MemoryService.Breakdown(info);

        Assert.Equal(0UL, breakdown.Standby);
        Assert.Equal(900UL, breakdown.InUse);
    }

    private static MemoryService.MemInfo ParsedMemInfo()
    {
        Assert.True(MemoryService.TryParseMemInfo(Encoding.ASCII.GetBytes(MemInfoText), out MemoryService.MemInfo info));
        return info;
    }

    [Fact]
    public void ParseUdevMemoryDevices_Is_Empty_Without_Memory_Devices() =>
        Assert.Empty(MemoryService.ParseUdevMemoryDevices(["E:MEMORY_ARRAY_NUM_DEVICES=0", "E:MEMORY_DEVICE_X_SIZE=1"]));

    [Fact]
    public void ParseUdevMemoryDevices_Reads_Each_Device_In_Slot_Order()
    {
        List<MemoryDevice> devices = MemoryService.ParseUdevMemoryDevices(UdevLines);

        Assert.Equal([1, 2, 11], devices.Select(device => device.Slot));

        MemoryDevice first = devices[0];

        Assert.Equal(8192u, first.SizeInMegabytes);
        Assert.Equal((ushort)3733, first.Speed);
        Assert.Equal((ushort)3200, first.ConfiguredClockSpeed);
        Assert.Equal("LPDDR4", first.MemoryType);
        Assert.Equal("Row Of Chips", first.FormFactor);
        Assert.Equal("ChannelA-DIMM0", first.DeviceLocator);
        Assert.Equal("BANK 0", first.BankLocator);
        Assert.Equal("Micron", first.Manufacturer);
        Assert.Equal("MT53E1G32D4NQ-053", first.PartNumber);
        Assert.Equal("N/A", first.SerialNumber);
    }

    [Fact]
    public void ParseUdevMemoryDevices_Shows_An_Empty_Slot_With_No_Size()
    {
        MemoryDevice empty = MemoryService.ParseUdevMemoryDevices(UdevLines)[1];

        Assert.Equal(0u, empty.SizeInMegabytes);
        Assert.Equal("ChannelB-DIMM0", empty.DeviceLocator);
        Assert.Equal("Unknown", empty.MemoryType);
    }

    [Theory]
    [InlineData(100UL, 50UL,  1.0)]  // a counter that went back
    [InlineData(100UL, 150UL, 0.0)]  // no time passed
    public void RatePerSecond_Is_Null_When_It_Cannot_Be_Known(ulong previous, ulong current, double seconds) =>
        Assert.Null(MemoryService.RatePerSecond(
            previous,
            current,
            seconds,
            1.0));

    [Theory]
    [InlineData(100UL, 150UL, 2.0, 4096.0, 102400.0)]
    [InlineData(100UL, 100UL, 1.0, 1.0,    0.0)]
    public void RatePerSecond_Scales_The_Change(
        ulong  previous,
        ulong  current,
        double seconds,
        double scale,
        double expected) =>
        Assert.Equal(expected, MemoryService.RatePerSecond(
            previous,
            current,
            seconds,
            scale));

    [Theory]
    [InlineData(0.0,  0.0,  MemoryPressure.Normal)]
    [InlineData(9.99, 5.0,  MemoryPressure.Normal)]
    [InlineData(10.0, 5.0,  MemoryPressure.Warning)]
    [InlineData(40.0, 10.0, MemoryPressure.Critical)]
    public void ToMemoryPressure_Rises_With_The_Stall_Time(double some, double full, MemoryPressure expected) =>
        Assert.Equal(expected, MemoryService.ToMemoryPressure(some, full));

    [Fact]
    public void TryParseMemInfo_Falls_Back_When_The_Kernel_Has_No_MemAvailable()
    {
        Assert.True(MemoryService.TryParseMemInfo(
            "MemTotal: 1000 kB\nMemFree: 100 kB\nBuffers: 20 kB\nCached: 300 kB\n"u8,
            out MemoryService.MemInfo info));

        Assert.Equal(420UL * 1024, info.Available);
    }

    [Fact]
    public void TryParseMemInfo_Is_False_Without_A_Total() =>
        Assert.False(MemoryService.TryParseMemInfo("MemFree: 100 kB\n"u8, out _));

    [Fact]
    public void TryParseMemInfo_Reads_Bytes_And_Keeps_Cached_Apart_From_SwapCached()
    {
        MemoryService.MemInfo info = ParsedMemInfo();

        Assert.Equal(16384000UL * 1024, info.Total);
        Assert.Equal(3712000UL * 1024, info.Available);
        Assert.Equal(6980000UL * 1024, info.Cached);
        Assert.Equal(41913528UL * 1024, info.CommittedAs);
        Assert.Equal(4194300UL * 1024, info.SwapTotal);
    }

    [Fact]
    public void TryParseMemInfo_Reads_This_Machine()
    {
        Assert.True(MemoryService.TryParseMemInfo(File.ReadAllBytes("/proc/meminfo"), out MemoryService.MemInfo info));

        Assert.True(info.Total > 0);
        Assert.InRange(info.Available, 1UL, info.Total);
    }

    [Fact]
    public void TryParsePressure_Is_False_Without_A_Some_Line() =>
        Assert.False(MemoryService.TryParsePressure("full avg10=4.25 avg60=1.00 avg300=0.50 total=45\n"u8, out _, out _));

    [Fact]
    public void TryParsePressure_Reads_Some_And_Full()
    {
        Assert.True(MemoryService.TryParsePressure(
            "some avg10=12.50 avg60=3.00 avg300=1.00 total=123\nfull avg10=4.25 avg60=1.00 avg300=0.50 total=45\n"u8,
            out double some,
            out double full));

        Assert.Equal(12.5, some);
        Assert.Equal(4.25, full);
    }

    [Fact]
    public void TryParseVmStat_Reads_The_Paging_Counts()
    {
        Assert.True(MemoryService.TryParseVmStat(
            "pgpgin 13191787\npswpin 175811\npswpout 839397\npgfault 103956727\npgmajfault 168299\n"u8,
            out MemoryService.VmCounters counters));

        Assert.Equal(new MemoryService.VmCounters(
            175811,
            839397,
            103956727,
            168299), counters);
    }

    [Fact]
    public void TryParseVmStat_Reads_This_Machine() =>
        Assert.True(MemoryService.TryParseVmStat(File.ReadAllBytes("/proc/vmstat"), out _));
}
#endif
