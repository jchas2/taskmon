#if __LINUX__
using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Task.Monitor.Cli.Utils;
using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.Network;

public partial class NetworkService
{
    // ARPHRD_* values from linux/if_arp.h: the link type in /sys/class/net/<name>/type.
    internal const int ArpHardwareEther      = 1;
    internal const int ArpHardwareInfiniband = 32;
    internal const int ArpHardwarePpp        = 512;
    internal const int ArpHardwareRawIp      = 519;
    internal const int ArpHardwareTunnel     = 768;
    internal const int ArpHardwareTunnel6    = 769;
    internal const int ArpHardwareLoopback   = 772;
    internal const int ArpHardwareSit        = 776;
    internal const int ArpHardwareIpGre      = 778;
    internal const int ArpHardwareIp6Gre     = 823;
    internal const int ArpHardwareNone       = 65534;

    private const int    InterfaceFlagUp = 0x1;
    private const string IPv4RoutePath   = "/proc/net/route";
    private const string IPv6RoutePath   = "/proc/net/ipv6_route";
    private const string SysClassNet     = "/sys/class/net";

    // RTF_REJECT: an unreachable route, which the kernel adds as an IPv6 default on lo.
    private const uint RouteFlagReject = 0x200;
    private const uint RouteFlagUp     = 0x1;

    private readonly Dictionary<string, ulong> interfaceIndexes = new(StringComparer.Ordinal);

    // What the kernel knows of an interface, from /sys/class/net/<name>.
    internal readonly record struct LinkInfo(
        int     Type,
        bool    HasDevice,
        bool    IsWireless,
        string? DevType);

    private static NetworkDevice BuildNetworkDevice(
        string                   name,
        uint                     index,
        IReadOnlyList<IPAddress> addresses,
        string?                  primaryInterface)
    {
        string sysPath = Path.Combine(SysClassNet, name);

        LinkInfo link = new(
            (int)(SysFs.ReadLong(Path.Combine(sysPath, "type")) ?? 0),
            Directory.Exists(Path.Combine(sysPath, "device")),
            Directory.Exists(Path.Combine(sysPath, "wireless")) || Directory.Exists(Path.Combine(sysPath, "phy80211")),
            ReadDevType(sysPath));

        string operationalStatus = ParseOperationalStatus(
            SysFs.ReadText(Path.Combine(sysPath, "operstate")),
            SysFs.ReadText(Path.Combine(sysPath, "flags")) is { } flags && TryParseHex(flags, out uint value) ? value : 0,
            SysFs.ReadLong(Path.Combine(sysPath, "carrier")) == 1);

        bool isUp       = operationalStatus == "Up";
        bool isLoopback = link.Type == ArpHardwareLoopback;
        bool isPhysical = link.HasDevice && !isLoopback;

        bool isActive   = IsVisibleAdapter(
            isUp,
            isLoopback,
            isPeerLink: false,
            isPhysical,
            addresses);

        // The link speed file is in Mb/s; it's -1, or can't be read, while the link is down, and
        // Wi-Fi drivers don't fill it.
        long speedMegabits = SysFs.ReadLong(Path.Combine(sysPath, "speed")) ?? 0;

        NetworkDevice device = new();
        device.InterfaceIndex        = index;
        device.InterfaceLuid         = index; // Linux keys on the interface index; no LUID exists.
        device.Name                  = name;
        device.FriendlyName          = name;

        device.Description           = ReadDescription(
            name,
            sysPath,
            index,
            link);

        device.ConnectionType        = ParseConnectionType(link);
        device.PhysicalMedium        = ParsePhysicalMedium(link);
        device.MacAddress            = ParseMacAddress(SysFs.ReadText(Path.Combine(sysPath, "address")));
        device.IPv4Addresses         = [.. addresses.Where(address => address.AddressFamily == AddressFamily.InterNetwork).Select(address => address.ToString())];
        device.IPv6Addresses         = [.. addresses.Where(address => address.AddressFamily == AddressFamily.InterNetworkV6).Select(address => address.ToString())];
        device.TransmitLinkSpeed     = speedMegabits > 0 ? (ulong)speedMegabits * BitsPerMegabit : 0;
        device.ReceiveLinkSpeed      = device.TransmitLinkSpeed;
        device.OperationalStatus     = operationalStatus;
        device.IsActive              = isActive;
        device.CountsTowardAggregate = isActive && isPhysical;
        device.IsPrimary             = name == primaryInterface;

        return device;
    }

    // The interface of the default route with the lowest metric (i.e. 100 for wired Ethernet), IPv4 first.
    // Note: The kernel assigns metric numbers by connection type. 
    internal static string? FindPrimaryInterface(IEnumerable<string> ipv4Routes, IEnumerable<string> ipv6Routes)
    {
        string? best       = null;
        long    bestMetric = long.MaxValue;

        foreach (string line in ipv4Routes.Skip(1)) {
            string[] fields = line.Split('\t', ' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            if (fields.Length >= 8 &&
                fields[1] == "00000000" &&
                fields[7] == "00000000" &&
                TryParseHex(fields[3], out uint flags) &&
                (flags & RouteFlagUp) != 0 &&
                long.TryParse(
                    fields[6],
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out long metric) &&
                metric < bestMetric) {

                best       = fields[0];
                bestMetric = metric;
            }
        }

        if (best != null) {
            return best;
        }

        foreach (string line in ipv6Routes) {
            string[] fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            if (fields.Length >= 10 &&
                fields[0].All(digit => digit == '0') &&
                fields[1] == "00" &&
                TryParseHex(fields[8], out uint flags) &&
                (flags & RouteFlagUp) != 0 &&
                (flags & RouteFlagReject) == 0 &&
                TryParseHex(fields[5], out uint metric) &&
                metric < bestMetric) {

                best       = fields[9];
                bestMetric = metric;
            }
        }

        return best;
    }

    private static bool IsTunnel(int type) =>
        type is ArpHardwareNone 
             or ArpHardwareTunnel 
             or ArpHardwareTunnel6 
             or ArpHardwareSit 
             or ArpHardwareIpGre 
             or ArpHardwareIp6Gre;

    private NetworkSpecs? OnStartNetworkSpecs()
    {
        string[] names;

        try {
            names = Directory.EnumerateFileSystemEntries(SysClassNet).Select(Path.GetFileName).OfType<string>().ToArray();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            Trace.WriteLine($"{ServiceName}: {SysClassNet} FAILED {ex.Message}");
            return null;
        }

        Dictionary<string, List<IPAddress>> addresses;

        try {
            addresses = ReadAddresses();
        }
        catch (NetworkInformationException nie) {
            ExceptionHelper.LogException(nie);
            return null;
        }

        string? primaryInterface = FindPrimaryInterface(ReadLines(IPv4RoutePath), ReadLines(IPv6RoutePath));

        NetworkSpecs specs = new();
        interfaceIndexes.Clear();

        foreach (string name in names) {
            if (SysFs.ReadLong(Path.Combine(SysClassNet, name, "ifindex")) is not { } index || index <= 0) {
                continue;
            }

            interfaceIndexes[name] = (ulong)index;

            specs.Devices.Add(BuildNetworkDevice(
                name,
                (uint)index,
                addresses.GetValueOrDefault(name) ?? [],
                primaryInterface));
        }

        specs.Devices.Sort(CompareAdapters);
        return specs;
    }

    internal static string ParseConnectionType(LinkInfo link) =>
        link.Type switch {
            ArpHardwareLoopback                          => "Loopback",
            ArpHardwarePpp                               => "PPP",
            ArpHardwareRawIp                             => "Mobile Broadband",
            ArpHardwareInfiniband                        => "InfiniBand",
            ArpHardwareEther when link.IsWireless        => "Wi-Fi",
            ArpHardwareEther when link.DevType == "wwan" => "Mobile Broadband",
            ArpHardwareEther when link.HasDevice         => "Ethernet",
            ArpHardwareEther                             => "Virtual",
            _ when IsTunnel(link.Type)                   => "Tunnel",
                                                       _ => Constants.NotAvailable
        };

    internal static string ParseMacAddress(string? address)
    {
        // "64:4b:f0:39:6a:04" -> "64-4B-F0-39-6A-04".
        // Loopback's is all zeroes and a tunnel has none.
        
        if (string.IsNullOrEmpty(address)) {
            return string.Empty;
        }

        string[] parts = address.Split(':');
        byte[]   bytes = new byte[parts.Length];

        for (int i = 0; i < parts.Length; i++) {
            if (!byte.TryParse(
                parts[i],
                NumberStyles.AllowHexSpecifier,
                CultureInfo.InvariantCulture,
                out bytes[i])) {
                return string.Empty;
            }
        }

        return bytes.Any(part => part != 0) ? NetworkDeviceParser.FormatMacAddress(bytes) : string.Empty;
    }

    internal static string ParseOperationalStatus(string? operState, uint flags, bool hasCarrier) =>
        operState switch {
            "up"                                                => "Up",
            "down"                                              => "Down",
            "dormant"                                           => "Dormant",
            "testing"                                           => "Testing",
            "notpresent"                                        => "Not Present",
            "lowerlayerdown"                                    => "Lower Layer Down",
            _ when (flags & InterfaceFlagUp) != 0 && hasCarrier => "Up",
                                                              _ => "Unknown"
        };

    internal static string ParsePhysicalMedium(LinkInfo link) =>
        link switch {
            { Type: ArpHardwareInfiniband } => "InfiniBand",
            { Type: ArpHardwareRawIp }      => "Wireless WAN",
            { Type: not ArpHardwareEther }  => Constants.NotAvailable,
            { IsWireless: true }            => "Native 802.11",
            { DevType: "wwan" }             => "Wireless WAN",
            { DevType: "bluetooth" }        => "Bluetooth",
            { HasDevice: true }             => "802.3",
                                          _ => Constants.NotAvailable
        };

    private static Dictionary<string, List<IPAddress>> ReadAddresses()
    {
        Dictionary<string, List<IPAddress>> addresses = new(StringComparer.Ordinal);

        foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces()) {
            try {
                addresses[nic.Name] = [.. nic.GetIPProperties().UnicastAddresses.Select(unicast => unicast.Address)];
            }
            catch (NetworkInformationException nie) {
                ExceptionHelper.LogException(nie);
            }
        }

        return addresses;
    }

    private static string ReadDescription(
        string   name,
        string   sysPath,
        uint     index,
        LinkInfo link)
    {
        Dictionary<string, string> udev = UdevData.Read("n" + index.ToString(CultureInfo.InvariantCulture));

        string? vendor = UdevData.GetText(udev, "ID_VENDOR_FROM_DATABASE") ?? UdevData.GetText(udev, "ID_VENDOR");
        string? model  = UdevData.GetText(udev, "ID_MODEL_FROM_DATABASE")  ?? UdevData.GetText(udev, "ID_MODEL");

        if (model != null) {
            return vendor != null 
                ? $"{vendor} {model}" 
                : model;
        }

        return UdevData.GetText(udev, "ID_NET_DRIVER") ??
            (SysFs.ResolveLink(Path.Combine(sysPath, "device", "driver")) is { } driver ? Path.GetFileName(driver) : null) ??
            link.DevType ??
            name;
    }

    private static string? ReadDevType(string sysPath)
    {
        try {
            string path = Path.Combine(sysPath, "uevent");

            return File.Exists(path)
                ? File.ReadLines(path).FirstOrDefault(line => line.StartsWith("DEVTYPE=", StringComparison.Ordinal))?["DEVTYPE=".Length..]
                : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            return null;
        }
    }

    private static IEnumerable<string> ReadLines(string path)
    {
        try {
            return File.Exists(path) ? File.ReadAllLines(path) : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            return [];
        }
    }

    private static bool TryParseHex(string text, out uint value) =>
        uint.TryParse(
            text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) 
                ? text.AsSpan(2) 
                : text.AsSpan(),
            NumberStyles.AllowHexSpecifier,
            CultureInfo.InvariantCulture,
            out value);
}
#endif
