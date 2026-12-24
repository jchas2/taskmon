#if __LINUX__
using System.Text;
using Task.Monitor.System.Services.Network;
using static Task.Monitor.System.Services.Network.NetworkService;

namespace Task.Monitor.System.Services.Tests.Network;

public sealed class NetworkLinkTests
{
    private const string IPv4Header = "Iface\tDestination\tGateway \tFlags\tRefCnt\tUse\tMetric\tMask\t\tMTU\tWindow\tIRTT";

    private static readonly LinkInfo Ethernet = new(
        ArpHardwareEther,
        HasDevice: true,
        IsWireless: false,
        DevType: null);

    [Fact]
    public void FindPrimaryInterface_Falls_Back_To_The_IPv6_Default_Route_But_Not_A_Reject_Route()
    {
        string[] ipv6 = [
            "00000000000000000000000000000000 00 00000000000000000000000000000000 00 00000000000000000000000000000000 ffffffff 00000001 00000000 00200200       lo",
            "00000000000000000000000000000000 00 00000000000000000000000000000000 00 fe800000000000000000000000000001 00000400 00000001 00000000 00000003   wlp2s0"
        ];

        Assert.Equal("wlp2s0", FindPrimaryInterface([IPv4Header], ipv6));
    }

    [Fact]
    public void FindPrimaryInterface_Is_Null_Without_A_Default_Route() =>
        Assert.Null(FindPrimaryInterface([IPv4Header, "enp228s0\t0001A8C0\t00000000\t0001\t0\t0\t100\t00FFFFFF\t0\t0\t0"], []));

    [Fact]
    public void FindPrimaryInterface_Takes_The_IPv4_Default_Route_With_The_Lowest_Metric()
    {
        string[] ipv4 = [
            IPv4Header,
            "wlp2s0\t00000000\t0101A8C0\t0003\t0\t0\t600\t00000000\t0\t0\t0",
            "enp228s0\t0001A8C0\t00000000\t0001\t0\t0\t100\t00FFFFFF\t0\t0\t0",
            "enp228s0\t00000000\t0101A8C0\t0003\t0\t0\t100\t00000000\t0\t0\t0"
        ];

        Assert.Equal("enp228s0", FindPrimaryInterface(ipv4, []));
    }

    [Theory]
    [InlineData(ArpHardwareLoopback, false, false, null, "Loopback")]
    [InlineData(ArpHardwareEther, true, false, null, "Ethernet")]
    [InlineData(ArpHardwareEther, true, true, "wlan", "Wi-Fi")]
    [InlineData(ArpHardwareEther, true, false, "wwan", "Mobile Broadband")]
    [InlineData(ArpHardwareEther, false, false, "bridge", "Virtual")]
    [InlineData(ArpHardwareNone, false, false, "wireguard", "Tunnel")]
    [InlineData(ArpHardwareSit, false, false, null, "Tunnel")]
    [InlineData(ArpHardwarePpp, false, false, null, "PPP")]
    [InlineData(1000, false, false, null, "N/A")]
    public void ParseConnectionType_Reads_The_Link_Type(
        int     type,
        bool    hasDevice,
        bool    isWireless,
        string? devType,
        string  expected) =>
        Assert.Equal(expected, ParseConnectionType(new LinkInfo(
            type,
            hasDevice,
            isWireless,
            devType)));

    [Theory]
    [InlineData("64:4b:f0:39:6a:04", "64-4B-F0-39-6A-04")]
    [InlineData("00:00:00:00:00:00", "")]
    [InlineData("", "")]
    [InlineData(null, "")]
    [InlineData("zz:00", "")]
    public void ParseMacAddress_Formats_As_Windows_Does(string? address, string expected) =>
        Assert.Equal(expected, ParseMacAddress(address));

    [Theory]
    [InlineData("up", 0x1003u, true, "Up")]
    [InlineData("down", 0x1002u, false, "Down")]
    [InlineData("lowerlayerdown", 0x1003u, false, "Lower Layer Down")]
    [InlineData("unknown", 0x9u, true, "Up")]
    [InlineData("unknown", 0x8u, true, "Unknown")]
    [InlineData("unknown", 0x1u, false, "Unknown")]
    [InlineData(null, 0x0u, false, "Unknown")]
    public void ParseOperationalStatus_Counts_An_Unknown_Link_That_Is_Up_With_A_Carrier(
        string? operState,
        uint    flags,
        bool    hasCarrier,
        string  expected) =>
        Assert.Equal(expected, ParseOperationalStatus(operState, flags, hasCarrier));

    [Fact]
    public void ParsePhysicalMedium_Names_Ethernet_And_Wi_Fi_As_Windows_Does()
    {
        Assert.Equal("802.3", ParsePhysicalMedium(Ethernet));
        Assert.Equal("Native 802.11", ParsePhysicalMedium(Ethernet with { IsWireless = true }));
        Assert.Equal("Bluetooth", ParsePhysicalMedium(Ethernet with { DevType = "bluetooth" }));
        Assert.Equal("N/A", ParsePhysicalMedium(Ethernet with { HasDevice = false }));

        Assert.Equal("N/A", ParsePhysicalMedium(new LinkInfo(
            ArpHardwareLoopback,
            false,
            false,
            null)));
    }

    [Fact]
    public void TryParseInterfaceLine_Reads_A_Counter_Run_Into_The_Colon()
    {
        byte[] line      = Encoding.ASCII.GetBytes("  eth0:4294967296 1 0 0 0 0 0 0 2 3 0 0 0 0 0 0");
        ulong[] counters = new ulong[16];

        Assert.True(TryParseInterfaceLine(line, out ReadOnlySpan<byte> name, counters));

        Assert.Equal("eth0", Encoding.ASCII.GetString(name));
        Assert.Equal(4294967296ul, counters[0]);
    }

    [Fact]
    public void TryParseInterfaceLine_Reads_The_Name_And_All_Counters()
    {
        byte[] line      = Encoding.ASCII.GetBytes("enp228s0: 9876 54 1 2 0 0 0 7 1234 32 3 4 0 0 0 0");
        ulong[] counters = new ulong[16];

        Assert.True(TryParseInterfaceLine(line, out ReadOnlySpan<byte> name, counters));

        Assert.Equal("enp228s0", Encoding.ASCII.GetString(name));
        Assert.Equal([9876ul, 54, 1, 2, 0, 0, 0, 7, 1234, 32, 3, 4, 0, 0, 0, 0], counters);
    }

    [Theory]
    [InlineData("Inter-|   Receive                                                |  Transmit")]
    [InlineData(" face |bytes    packets errs drop fifo frame compressed multicast|bytes    packets errs drop fifo colls carrier compressed")]
    [InlineData("eth0: 1 2 3")]
    public void TryParseInterfaceLine_Skips_The_Headers_And_Short_Lines(string text) =>
        Assert.False(TryParseInterfaceLine(Encoding.ASCII.GetBytes(text), out _, new ulong[16]));
}
#endif
