#if __LINUX__
using System.Text.Json;
using Task.Monitor.System.Services.Disk;
using Task.Monitor.System.Services.Health;

namespace Task.Monitor.System.Services.Tests.Health;

public sealed class UdisksDriveHealthTests
{
    private const string Attributes = """{"type":"a{sv}","data":[{"avail_spare":{"type":"y","data":100},"percent_used":{"type":"y","data":7},"media_errors":{"type":"t","data":3},"power_cycles":{"type":"t","data":157}}]}""";
    private const string DrivePath  = "/org/freedesktop/UDisks2/drives/APPLE_SSD_AP0512N_C02051300X7P9KC1X";
    private const string NoWarnings = """{"type":"as","data":[]}""";

    private readonly List<IReadOnlyList<string>> calls = [];

    [Fact]
    public void An_NVMe_Drive_s_Health_Comes_From_Its_Log()
    {
        List<string> notes = [];

        DriveHealth drive = Assert.Single(new UdisksDriveHealth(Fake(() => true, """{"type":"as","data":["temperature","readonly"]}""")).Read([Disk(2, "nvme0n1")], notes));

        Assert.Equal(new DriveHealth(
            2,
            0x0A,
            7,
            3), drive);

        Assert.Equal(["udisks OK, health read for 1 of 1 NVMe drives"], notes);
        Assert.Contains(calls, call => call.SequenceEqual([
            "--system", "--json=short", "--auto-start=no", "get-property", "org.freedesktop.UDisks2",
            "/org/freedesktop/UDisks2/block_devices/nvme0n1", "org.freedesktop.UDisks2.Block", "Drive"
        ]));
    }

    [Fact]
    public void A_Drive_udisks_Does_Not_Know_Is_Looked_For_Again()
    {
        bool known = false;

        UdisksDriveHealth udisks = new(Fake(() => known));

        Assert.Empty(udisks.Read([Disk(0, "nvme0n1")], null));

        known = true;

        Assert.Single(udisks.Read([Disk(0, "nvme0n1")], null));
    }

    [Fact]
    public void A_Found_Drive_Is_Not_Looked_For_Again()
    {
        UdisksDriveHealth udisks = new(Fake(() => true));

        udisks.Read([Disk(0, "nvme0n1")], null);
        udisks.Read([Disk(0, "nvme0n1")], null);

        Assert.Single(calls, call => call.Contains("Drive"));
    }

    [Theory]
    [InlineData(new string[0], 0x00)]
    [InlineData(new[] { "spare" }, 0x01)]
    [InlineData(new[] { "degraded", "volatile_mem", "pmr_readonly" }, 0x34)]
    [InlineData(new[] { "something_new" }, 0x00)]
    public void CriticalWarning_Sets_The_Bit_udisks_Names(string[] names, byte expected) =>
        Assert.Equal(expected, UdisksDriveHealth.CriticalWarning(names));

    private static DiskDevice Disk(int index, string kernelName, string busType = "NVMe") =>
        new() { Index = index, KernelName = kernelName, BusType = busType };

    [Theory]
    [InlineData("nvme0n1", "nvme0n1")]
    [InlineData("dm-0", "dm_2d0")]
    [InlineData("a_b", "a_5fb")]
    public void EscapeObjectName_Writes_Other_Characters_As_Hex(string name, string expected) =>
        Assert.Equal(expected, UdisksDriveHealth.EscapeObjectName(name));

    private Func<IReadOnlyList<string>, string?> Fake(Func<bool> known, string warnings = NoWarnings) =>
        arguments => {
            calls.Add(arguments);

            if (arguments.Contains("Drive")) {
                return known() ? $$"""{"type":"o","data":"{{DrivePath}}"}""" : null;
            }

            return arguments.Contains("SmartGetAttributes") ? Attributes : warnings;
        };

    [Fact]
    public void Only_NVMe_Drives_Are_Read()
    {
        List<string> notes = [];

        Assert.Empty(new UdisksDriveHealth(Fake(() => true)).Read([Disk(0, "sda", "SATA"), Disk(1, string.Empty)], notes));
        Assert.Empty(calls);
        Assert.Empty(notes);
    }

    [Fact]
    public void Parse_Needs_The_Log_And_The_Warnings()
    {
        JsonElement attributes = JsonDocument.Parse(Attributes).RootElement.GetProperty("data");
        JsonElement warnings   = JsonDocument.Parse(NoWarnings).RootElement.GetProperty("data");
        JsonElement empty      = JsonDocument.Parse("""[{"percent_used":{"type":"y","data":7}}]""").RootElement;

        Assert.NotNull(UdisksDriveHealth.Parse(0, attributes, warnings));
        Assert.Null(UdisksDriveHealth.Parse(0, attributes, null));
        Assert.Null(UdisksDriveHealth.Parse(0, null, warnings));
        Assert.Null(UdisksDriveHealth.Parse(0, empty, warnings));
    }

    [Fact]
    public void Without_udisks_No_Drive_Is_Read()
    {
        List<string> notes = [];

        Assert.Empty(new UdisksDriveHealth(_ => null).Read([Disk(0, "nvme0n1")], notes));
        Assert.Equal(["udisks NOT AVAILABLE, health read for 0 of 1 NVMe drives"], notes);
    }
}
#endif
