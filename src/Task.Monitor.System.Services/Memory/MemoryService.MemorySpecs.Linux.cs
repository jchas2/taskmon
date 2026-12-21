#if __LINUX__
using System.Diagnostics;
using System.Globalization;
using Task.Monitor.System.Native;
using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.Memory;

public partial class MemoryService
{
    private const string DmiTablePath     = "/sys/firmware/dmi/tables/DMI";
    private const string UdevDevicePrefix = "E:MEMORY_DEVICE_";
    private const string UdevDmiPath      = "/run/udev/data/+dmi:id";

    private void OnStartMemorySpecs(MemorySpecs specs)
    {
        specs.Devices.Clear();

        // The firmware's SMBIOS table, which only root can read.
        byte[] table  = new byte[8192];
        int    length = ProcFs.Read(DmiTablePath, ref table, out int error);

        if (length > 0) {
            specs.Devices.AddRange(MemoryDeviceParser.ParseTable(table.AsSpan(0, length)));
            Trace.WriteLine($"{ServiceName}: SMBIOS {DmiTablePath} OK, {length} bytes, {specs.Devices.Count} memory devices");
        }
        else {
            Trace.WriteLine($"{ServiceName}: SMBIOS {DmiTablePath} FAILED {ErrorCodes.Describe(error)}");
        }

        // systemd's udev decodes the memory devices from the same table at boot, as root, and
        // keeps them where anyone can read them.
        if (specs.Devices.Count == 0) {
            List<MemoryDevice> devices = ReadUdevMemoryDevices();

            specs.Devices.AddRange(devices);
            Trace.WriteLine(devices.Count > 0
                ? $"{ServiceName}: udev {UdevDmiPath} OK, {devices.Count} memory devices"
                : $"{ServiceName}: udev {UdevDmiPath} has no memory devices");
        }

        // Virtual machines and some firmware list no memory devices.
        if (specs.Devices.Count == 0) {
            byte[] memInfoBuffer = new byte[8192];

            length = ProcFs.Read(MemInfoPath, ref memInfoBuffer, out _);

            if (length > 0 && TryParseMemInfo(memInfoBuffer.AsSpan(0, length), out MemInfo info)) {
                specs.Devices.Add(SystemMemoryDevice(info.Total));
                Trace.WriteLine($"{ServiceName}: no memory devices, showing the total Linux reports instead");
            }
        }
    }

    // Lines such as "E:MEMORY_DEVICE_0_SPEED_MTS=3733", one set per device, numbered from 0. An
    // empty slot has "PRESENT=0" and no size.
    internal static List<MemoryDevice> ParseUdevMemoryDevices(IEnumerable<string> lines)
    {
        SortedDictionary<int, Dictionary<string, string>> fieldsByDevice = new();

        foreach (string line in lines) {
            if (!line.StartsWith(UdevDevicePrefix, StringComparison.Ordinal)) {
                continue;
            }

            ReadOnlySpan<char> rest       = line.AsSpan(UdevDevicePrefix.Length);
            int                underscore = rest.IndexOf('_');
            int                equals     = rest.IndexOf('=');

            if (underscore <= 0 ||
                equals < underscore ||
                !int.TryParse(
                    rest[..underscore],
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out int index)) {

                continue;
            }

            if (!fieldsByDevice.TryGetValue(index, out Dictionary<string, string>? fields)) {
                fields = new Dictionary<string, string>(StringComparer.Ordinal);
                fieldsByDevice.Add(index, fields);
            }

            fields[rest[(underscore + 1)..equals].ToString()] = rest[(equals + 1)..].Trim().ToString();
        }

        List<MemoryDevice> devices = [];

        foreach ((int index, Dictionary<string, string> fields) in fieldsByDevice) {
            string Text(string name, string missing) =>
                fields.TryGetValue(name, out string? value) && value.Length > 0 ? value : missing;

            ulong Number(string name) =>
                fields.TryGetValue(name, out string? value) &&
                ulong.TryParse(
                    value,
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out ulong number)
                    ? number
                    : 0;

            devices.Add(new MemoryDevice {
                SizeInMegabytes      = (uint)Math.Min(Number("SIZE") / BytesPerMegabyte, uint.MaxValue),
                Speed                = (ushort)Math.Min(Number("SPEED_MTS"), ushort.MaxValue),
                ConfiguredClockSpeed = (ushort)Math.Min(Number("CONFIGURED_SPEED_MTS"), ushort.MaxValue),
                Slot                 = index + 1,
                MemoryType           = Text("TYPE", "Unknown"),
                FormFactor           = Text("FORM_FACTOR", "Unknown"),
                DeviceLocator        = Text("LOCATOR", Constants.NotAvailable),
                BankLocator          = Text("BANK_LOCATOR", Constants.NotAvailable),
                Manufacturer         = Text("MANUFACTURER", Constants.NotAvailable),
                SerialNumber         = Text("SERIAL_NUMBER", Constants.NotAvailable),
                PartNumber           = Text("PART_NUMBER", Constants.NotAvailable)
            });
        }

        return devices;
    }

    private static List<MemoryDevice> ReadUdevMemoryDevices()
    {
        try {
            return File.Exists(UdevDmiPath) ? ParseUdevMemoryDevices(File.ReadLines(UdevDmiPath)) : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            return [];
        }
    }
}
#endif
