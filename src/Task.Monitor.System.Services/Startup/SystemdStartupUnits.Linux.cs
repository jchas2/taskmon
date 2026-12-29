#if __LINUX__
using System.Text;
using Task.Monitor.System.Services.SystemdServices;

namespace Task.Monitor.System.Services.Startup;

internal sealed class SystemdStartupUnits
{
    private const int RereadEveryScans = 15;

    private const string ShowProperties = "Id,FragmentPath,ExecStart,Triggers";

    private static readonly string[] listOptions = ["--plain", "--no-legend", "--no-pager", "--full"];

    private int        scansSinceRead;
    private string?    stamp;
    private List<Unit> units = [];

    internal sealed record Unit(
        string  Name,
        bool    Enabled,
        bool    ForEveryUser,
        string? Command,
        string? FragmentPath);

    internal static Unit BuildUnit(
        string                                         name,
        string                                         state,
        string?                                        globalState,
        Dictionary<string, Dictionary<string, string>> details)
    {
        Dictionary<string, string>? unit = details.GetValueOrDefault(name);

        // A socket, timer or path unit starts another unit, whose command is what runs. A unit it names
        // that wasn't asked about is shown by name.
        string? command = SystemdServiceLookup.ParseCommand(unit?.GetValueOrDefault("ExecStart"));

        if (command is null && TriggeredUnit(unit) is { } triggered) {
            command = SystemdServiceLookup.ParseCommand(details.GetValueOrDefault(triggered)?.GetValueOrDefault("ExecStart")) ?? triggered;
        }

        return new Unit(
            name,
            state != "disabled",
            IsEnabled(globalState),
            command,
            NonEmpty(unit?.GetValueOrDefault("FragmentPath")));
    }

    public List<Unit> Find(
        string[]                             userArguments,
        IReadOnlyList<string>                unitFolders,
        Func<IReadOnlyList<string>, string?> systemctl,
        List<string>                         notes)
    {
        string current = FolderStamp(unitFolders);

        if (current == stamp && ++scansSinceRead < RereadEveryScans) {
            return units;
        }

        if (systemctl([.. userArguments, "list-unit-files", .. listOptions]) is not { } userList) {
            notes.Add("systemd user units FAILED, systemctl list-unit-files didn't run");
            stamp = null;
            return units = [];
        }

        Dictionary<string, string> states       = SystemdServiceLookup.ParseUnitFiles(userList);
        Dictionary<string, string> globalStates = SystemdServiceLookup.ParseUnitFiles(systemctl(["--global", "list-unit-files", .. listOptions]));

        List<string> names = [.. states.Where(IsListed).Select(unitFile => unitFile.Key).Order(StringComparer.Ordinal)];

        // The services the socket, timer and path units start are asked about in the same call.
        Dictionary<string, Dictionary<string, string>> details = Show(
            [.. names.Union(names.Select(SameNamedService).OfType<string>(), StringComparer.Ordinal)],
            userArguments,
            systemctl);

        units = [.. names.Select(name => BuildUnit(
            name,
            states[name],
            globalStates.GetValueOrDefault(name),
            details))];

        stamp          = current;
        scansSinceRead = 0;

        notes.Add(
            $"systemd user units OK, {units.Count} listed: {units.Count(unit => unit.Enabled)} enabled, " +
            $"{units.Count(unit => unit.ForEveryUser)} of them for every user");

        return units;
    }

    internal static string FolderStamp(IReadOnlyList<string> folders)
    {
        StringBuilder text = new();

        foreach (string folder in folders) {
            DirectoryInfo directory = new(folder);

            if (!directory.Exists) {
                continue;
            }

            text.Append(folder)
                .Append(':')
                .Append(directory.LastWriteTimeUtc.Ticks)
                .Append(';');

            try {
                foreach (DirectoryInfo child in directory.EnumerateDirectories().OrderBy(child => child.Name, StringComparer.Ordinal)) {
                    text.Append(child.Name)
                        .Append(':')
                        .Append(child.LastWriteTimeUtc.Ticks)
                        .Append(';');
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
                text.Append("unreadable;");
            }
        }

        return text.ToString();
    }

    internal static bool IsEnabled(string? state) => state is "enabled" or "enabled-runtime";

    // Templates such as wireplumber@.service can't run themselves.
    private static bool IsListed(KeyValuePair<string, string> unitFile) =>
        (IsEnabled(unitFile.Value) || unitFile.Value == "disabled") && !unitFile.Key.Contains("@.", StringComparison.Ordinal);

    private static string? NonEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    internal static string? SameNamedService(string unit)
    {
        int dot = unit.LastIndexOf('.');

        // A socket, timer or path unit starts the service of its own name unless it names another.
        return dot > 0 && unit[dot..] is ".socket" or ".timer" or ".path"
            ? unit[..dot] + ".service"
            : null;
    }

    private static Dictionary<string, Dictionary<string, string>> Show(
        List<string>                         names,
        string[]                             userArguments,
        Func<IReadOnlyList<string>, string?> systemctl)
    {
        if (names.Count == 0 || systemctl([.. userArguments, "show", "--no-pager", $"--property={ShowProperties}", .. names]) is not { } output) {
            return new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);
        }

        return SystemdServiceLookup.ParseShowBlocks(output)
            .Where(block => block.GetValueOrDefault("Id") is { Length: > 0 })
            .DistinctBy(block => block["Id"])
            .ToDictionary(block => block["Id"], StringComparer.Ordinal);
    }

    private static string? TriggeredUnit(Dictionary<string, string>? unit) =>
        unit?.GetValueOrDefault("Triggers")?.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();

    internal static List<string> UnitFolders(
        string  home,
        string? configHome,
        string? dataHome,
        uint    uid)
    {
        string usualConfig = Path.Combine(home, ".config");
        string usualData   = Path.Combine(home, ".local", "share");

        string[] folders = [
            Path.Combine(Path.IsPathRooted(configHome) ? configHome : usualConfig, "systemd", "user"),
            Path.Combine(usualConfig, "systemd", "user"),
            "/etc/systemd/user",
            $"/run/user/{uid}/systemd/user",
            "/run/systemd/user",
            Path.Combine(Path.IsPathRooted(dataHome) ? dataHome : usualData, "systemd", "user"),
            Path.Combine(usualData, "systemd", "user"),
            "/usr/local/lib/systemd/user",
            "/usr/local/share/systemd/user",
            "/usr/lib/systemd/user",
            "/usr/share/systemd/user"
        ];

        return [.. folders.Distinct(StringComparer.Ordinal)];
    }
}
#endif
