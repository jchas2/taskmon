#if __LINUX__
using System.Globalization;

namespace Task.Monitor.System.Services.Common;

// A PCI device's address, domain:bus:device.function: "0000:00:02.0" as /sys and fdinfo give it,
// "00000000:01:00.0" as NVML does.
internal readonly record struct PciAddress(
    uint Domain,
    uint Bus,
    uint Device,
    uint Function)
{
    private const uint MaxBus      = 0xFF;
    private const uint MaxDevice   = 0x1F;
    private const uint MaxFunction = 0x7;

    // The address nearest the end of a /sys/devices path: the device itself, not the bridges above it.
    internal static PciAddress? FindInPath(string devicePath)
    {
        string[] parts = devicePath.Split('/');

        for (int i = parts.Length - 1; i >= 0; i--) {
            if (TryParse(parts[i], out PciAddress address)) {
                return address;
            }
        }

        return null;
    }

    // Linux has no adapter LUID. The address packed into one number, bus, device and function as the
    // kernel packs them with the domain above, names a GPU the same way wherever it's found:
    // /sys/class/drm, NVML, and the hwmon sensors of its PCI device.
    internal long ToLuid() => ((long)Domain << 16) | (Bus << 8) | (Device << 3) | Function;

    public override string ToString() => $"{Domain:x4}:{Bus:x2}:{Device:x2}.{Function:x1}";

    internal static bool TryParse(ReadOnlySpan<char> text, out PciAddress address)
    {
        address = default;

        int firstColon  = text.IndexOf(':');
        int secondColon = firstColon < 0 ? -1 : text[(firstColon + 1)..].IndexOf(':') + firstColon + 1;
        int dot         = text.LastIndexOf('.');

        if (firstColon <= 0 ||
            secondColon <= firstColon ||
            dot <= secondColon ||
            !TryParseHex(text[..firstColon], 8, out uint domain) ||
            !TryParseHex(text[(firstColon + 1)..secondColon], 2, out uint bus) ||
            !TryParseHex(text[(secondColon + 1)..dot], 2, out uint device) ||
            !TryParseHex(text[(dot + 1)..], 1, out uint function) ||
            bus > MaxBus ||
            device > MaxDevice ||
            function > MaxFunction) {

            return false;
        }

        address = new PciAddress(
            domain,
            bus,
            device,
            function);

        return true;
    }

    private static bool TryParseHex(ReadOnlySpan<char> digits, int maxLength, out uint value)
    {
        value = 0;

        return digits.Length > 0 &&
            digits.Length <= maxLength &&
            !digits.ContainsAnyExcept("0123456789abcdefABCDEF") &&
            uint.TryParse(
                digits,
                NumberStyles.AllowHexSpecifier,
                CultureInfo.InvariantCulture,
                out value);
    }
}
#endif
