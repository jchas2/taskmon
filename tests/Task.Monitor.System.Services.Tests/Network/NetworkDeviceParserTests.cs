using Task.Monitor.Interop.Win32;
using Task.Monitor.System.Services.Network;

namespace Task.Monitor.System.Services.Tests.Network;

public sealed class NetworkDeviceParserTests
{
    [Fact]
    public void Should_Compress_An_IPv6_Address()
    {
        byte[] addressBytes = new byte[16];
        addressBytes[15] = 1;

        Assert.Equal("::1", NetworkDeviceParser.FormatIPv6Address(addressBytes, scopeId: 0));
    }

    [Fact]
    public void Should_Count_A_Physical_Adapter_Toward_The_Aggregate() =>
        Assert.True(NetworkDeviceParser.CountsTowardAggregate(
            NetIoApi.IF_TYPE_ETHERNET_CSMACD, isActive: true));

    [Theory]
    [InlineData(NetIoApi.IF_TYPE_ETHERNET_CSMACD, "Ethernet")]
    [InlineData(NetIoApi.IF_TYPE_IEEE80211, "Wi-Fi")]
    [InlineData(NetIoApi.IF_TYPE_TUNNEL, "Tunnel")]
    [InlineData(NetIoApi.IF_TYPE_PROP_VIRTUAL, "Virtual")]
    [InlineData(NetIoApi.IF_TYPE_PPP, "PPP")]
    [InlineData(NetIoApi.IF_TYPE_SOFTWARE_LOOPBACK, "Loopback")]
    [InlineData(9999u, Constants.NotAvailable)]
    public void Should_Decode_Connection_Type(uint ifType, string expected) =>
        Assert.Equal(expected, NetworkDeviceParser.DecodeConnectionType(ifType));

    [Theory]
    [InlineData(NetIoApi.IfOperStatusUp, "Up")]
    [InlineData(NetIoApi.IfOperStatusDown, "Down")]
    [InlineData(NetIoApi.IfOperStatusLowerLayerDown, "Lower Layer Down")]
    public void Should_Decode_Operational_Status(uint operStatus, string expected) =>
        Assert.Equal(expected, NetworkDeviceParser.DecodeOperationalStatus(operStatus));

    [Theory]
    [InlineData(NetIoApi.NdisPhysicalMedium802_3, "802.3")]
    [InlineData(NetIoApi.NdisPhysicalMediumNative802_11, "Native 802.11")]
    [InlineData(NetIoApi.NdisPhysicalMediumBluetooth, "Bluetooth")]
    [InlineData(NetIoApi.NdisPhysicalMediumUnspecified, Constants.NotAvailable)]
    public void Should_Decode_Physical_Medium(uint physicalMediumType, string expected) =>
        Assert.Equal(expected, NetworkDeviceParser.DecodePhysicalMedium(physicalMediumType));

    [Fact]
    public void Should_Format_An_Empty_Mac_Address_As_Empty() =>
        Assert.Equal(string.Empty, NetworkDeviceParser.FormatMacAddress(ReadOnlySpan<byte>.Empty));

    [Fact]
    public void Should_Format_An_IPv4_Address()
    {
        byte[] addressBytes = [192, 168, 1, 178];

        Assert.Equal("192.168.1.178", NetworkDeviceParser.FormatIPv4Address(addressBytes));
    }

    [Fact]
    public void Should_Format_A_Link_Local_IPv6_Address_With_Its_Scope()
    {
        byte[] addressBytes = [
            0xFE, 0x80, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
            0x01, 0xA2, 0x2B, 0x3C, 0x4D, 0x5E, 0x6F, 0x70];

        Assert.Equal(
            "fe80::1a2:2b3c:4d5e:6f70%5",
            NetworkDeviceParser.FormatIPv6Address(addressBytes, scopeId: 5));
    }

    [Fact]
    public void Should_Format_A_Mac_Address()
    {
        byte[] physicalAddress = [0x02, 0x1A, 0x2B, 0x3C, 0x4D, 0x5E];

        Assert.Equal("02-1A-2B-3C-4D-5E", NetworkDeviceParser.FormatMacAddress(physicalAddress));
    }

    [Fact]
    public void Should_Keep_An_Inactive_Adapter_Out_Of_The_Aggregate() =>
        Assert.False(NetworkDeviceParser.CountsTowardAggregate(
            NetIoApi.IF_TYPE_ETHERNET_CSMACD, isActive: false));

    [Theory]
    [InlineData(NetIoApi.IF_TYPE_TUNNEL)]
    [InlineData(NetIoApi.IF_TYPE_PROP_VIRTUAL)]
    [InlineData(NetIoApi.IF_TYPE_PPP)]
    public void Should_Keep_Overlay_Adapters_Out_Of_The_Aggregate(uint ifType) =>
        Assert.False(NetworkDeviceParser.CountsTowardAggregate(ifType, isActive: true));

    [Fact]
    public void Should_Not_Treat_An_Adapter_Without_An_Address_As_Active() =>
        Assert.False(NetworkDeviceParser.IsActiveAdapter(
            NetIoApi.IF_TYPE_ETHERNET_CSMACD, NetIoApi.IfOperStatusUp, addressCount: 0));

    [Fact]
    public void Should_Not_Treat_A_Down_Adapter_As_Active() =>
        Assert.False(NetworkDeviceParser.IsActiveAdapter(
            NetIoApi.IF_TYPE_ETHERNET_CSMACD, NetIoApi.IfOperStatusDown, addressCount: 1));

    [Fact]
    public void Should_Not_Treat_Loopback_As_Active() =>
        Assert.False(NetworkDeviceParser.IsActiveAdapter(
            NetIoApi.IF_TYPE_SOFTWARE_LOOPBACK, NetIoApi.IfOperStatusUp, addressCount: 2));

    [Fact]
    public void Should_Pass_Through_A_Known_Link_Speed() =>
        Assert.Equal(1_000_000_000UL, NetworkDeviceParser.DecodeLinkSpeed(1_000_000_000UL));

    [Fact]
    public void Should_Reject_An_IPv4_Address_Of_The_Wrong_Length() =>
        Assert.Equal(string.Empty, NetworkDeviceParser.FormatIPv4Address([192, 168, 1]));

    [Fact]
    public void Should_Reject_An_IPv6_Address_Of_The_Wrong_Length() =>
        Assert.Equal(string.Empty, NetworkDeviceParser.FormatIPv6Address(new byte[8], scopeId: 0));

    [Fact]
    public void Should_Report_An_Unknown_Link_Speed_As_Zero() =>
        Assert.Equal(0UL, NetworkDeviceParser.DecodeLinkSpeed(ulong.MaxValue));

    [Fact]
    public void Should_Treat_An_Up_Adapter_With_An_Address_As_Active() =>
        Assert.True(NetworkDeviceParser.IsActiveAdapter(
            NetIoApi.IF_TYPE_ETHERNET_CSMACD, NetIoApi.IfOperStatusUp, addressCount: 1));
}
