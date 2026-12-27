#if __LINUX__
using System.Globalization;
using System.Text;
using System.Text.Json;
using Task.Monitor.System.Services.Disk;

namespace Task.Monitor.System.Services.Health;

internal sealed class UdisksDriveHealth(Func<IReadOnlyList<string>, string?> busctl)
{
    private const string BlockInterface = "org.freedesktop.UDisks2.Block";
    private const string BlockPrefix    = "/org/freedesktop/UDisks2/block_devices/";
    private const string NoObject       = "/";
    private const string NvmeBusType    = "NVMe";
    private const string NvmeInterface  = "org.freedesktop.UDisks2.NVMe.Controller";
    private const string Service        = "org.freedesktop.UDisks2";

    private static readonly string[] busOptions = ["--system", "--json=short", "--auto-start=no"];

    // udisks names the bits of the log's critical warning byte, lowest bit first.
    private static readonly string[] warningNames = [
        "spare",
        "temperature",
        "degraded",
        "readonly",
        "volatile_mem",
        "pmr_readonly"
    ];

    // Only the drives found are kept, so a drive udisks didn't know yet is looked for again.
    private readonly Dictionary<string, string> drivePaths = [];

    // The critical warning byte from udisks's names for its bits.
    internal static byte CriticalWarning(IEnumerable<string> names) =>
        (byte)names.Aggregate(0, (bits, name) => Array.IndexOf(warningNames, name) is >= 0 and var bit
            ? bits | 1 << bit
            : bits);

    private static JsonElement? Data(string? output)
    {
        if (string.IsNullOrWhiteSpace(output)) {
            return null;
        }

        try {
            using JsonDocument document = JsonDocument.Parse(output);

            return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty("data", out JsonElement data)
                ? data.Clone()
                : null;
        }
        catch (JsonException) {
            return null;
        }
    }

    internal static string EscapeObjectName(string name)
    {
        StringBuilder escaped = new();

        foreach (char c in name) {
            // udisks's object name for a block device: each character other than a letter or digit is
            // written as "_" and its hex code.
            if (char.IsAsciiLetterOrDigit(c)) {
                escaped.Append(c);
            }
            else {
                escaped.Append('_').Append(((int)c).ToString("x2", CultureInfo.InvariantCulture));
            }
        }

        return escaped.ToString();
    }

    private string? FindDrivePath(string kernelName)
    {
        if (drivePaths.TryGetValue(kernelName, out string? cached)) {
            return cached;
        }

        string? path = Data(busctl([
            .. busOptions,
            "get-property",
            Service,
            BlockPrefix + EscapeObjectName(kernelName),
            BlockInterface,
            "Drive"
        ])) is { ValueKind: JsonValueKind.String } data && data.GetString() is { } drive && drive != NoObject
            ? drive
            : null;

        if (path != null) {
            drivePaths[kernelName] = path;
        }

        return path;
    }

    internal static DriveHealth? Parse(int index, JsonElement? attributes, JsonElement? warnings)
    {
        if (attributes is not { ValueKind: JsonValueKind.Array } replies ||
            replies.GetArrayLength() == 0 ||
            replies[0].ValueKind != JsonValueKind.Object ||
            warnings is not { ValueKind: JsonValueKind.Array } names ||
            Value(replies[0], "percent_used") is not { } percentUsed ||
            Value(replies[0], "media_errors") is not { } mediaErrors) {

            return null;
        }

        List<string> set = [];

        foreach (JsonElement name in names.EnumerateArray()) {
            if (name.ValueKind == JsonValueKind.String && name.GetString() is { } text) {
                set.Add(text);
            }
        }

        return new DriveHealth(
            index,
            CriticalWarning(set),
            (int)Math.Min(percentUsed, int.MaxValue),
            mediaErrors);
    }

    public IReadOnlyList<DriveHealth> Read(IEnumerable<DiskDevice> disks, List<string>? notes)
    {
        List<DriveHealth> driveHealthList = [];
        int               nvmeCount       = 0;

        foreach (DiskDevice disk in disks) {
            if (disk.BusType != NvmeBusType || disk.KernelName.Length == 0) {
                continue;
            }

            nvmeCount++;

            if (FindDrivePath(disk.KernelName) is not { } drive) {
                continue;
            }

            JsonElement? attributes = Data(busctl([.. busOptions, "call", Service, drive, NvmeInterface, "SmartGetAttributes", "a{sv}", "0"]));
            JsonElement? warnings   = Data(busctl([.. busOptions, "get-property", Service, drive, NvmeInterface, "SmartCriticalWarning"]));

            if (Parse(disk.Index, attributes, warnings) is { } health) {
                driveHealthList.Add(health);
            }
            else {
                // The drive may have gone, and a new one taken its name.
                drivePaths.Remove(disk.KernelName);
            }
        }

        if (nvmeCount > 0) {
            notes?.Add(driveHealthList.Count > 0
                ? $"udisks OK, health read for {driveHealthList.Count} of {nvmeCount} NVMe drives"
                : $"udisks NOT AVAILABLE, health read for 0 of {nvmeCount} NVMe drives");
        }

        return driveHealthList;
    }

    // An unsigned number from a{sv}, where each value is an object of its D-Bus type and data.
    private static ulong? Value(JsonElement dictionary, string key) =>
        dictionary.TryGetProperty(key, out JsonElement value) &&
        value.ValueKind == JsonValueKind.Object &&
        value.TryGetProperty("data", out JsonElement data) &&
        data.TryGetUInt64(out ulong number)
            ? number
            : null;
}
#endif
