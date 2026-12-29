#if __LINUX__
using System.Text;
using System.Text.Json;

namespace Task.Monitor.System.Services.Health;

// Reads the reports the journal system holds.
internal sealed class JournalReports(Func<IReadOnlyList<string>, string?> journalctl)
{
    internal const string CoredumpMessageId       = "fc2e22bc6ee647b6b90729ab34a250b1";
    internal const string JournalStoppedMessageId = "d93fb3c9c24d451a97cea615ce59c00b";
    internal const string OomdKillMessageId       = "d989611b15e44c9dbf31e3c81256e4ed";

    private const string CursorField     = "__CURSOR";
    private const string Fields          = "MESSAGE,MESSAGE_ID,_TRANSPORT,COREDUMP_EXE,COREDUMP_COMM,COREDUMP_PID,UNIT,USER_UNIT";
    private const string KernelTransport = "kernel";
    private const string MessageIdField  = "MESSAGE_ID";

    private static readonly string[] outputOptions = ["--no-pager", "--quiet", "--output=json"];

    private readonly List<Entry> entries = [];

    private string?             cursor;
    private List<HealthReport>? restarts;

    internal sealed record Boot(string Id, DateTime FirstUtc, DateTime LastUtc);

    internal sealed record Entry(HealthReport Report, string BootId, int? Pid);

    internal static List<Entry> Deduplicate(IEnumerable<Entry> entries)
    {
        List<Entry> ordered = entries.OrderBy(entry => entry.Report.TimeUtc).ToList();

        HashSet<string> faulted = ordered
            .Where(entry => entry.Report.Cause == HealthReportCause.AppError && entry.Pid is not null)
            .Select(ProcessKey)
            .ToHashSet();

        HashSet<string> hung = [];

        return ordered
            .Where(entry => entry.Pid is null || entry.Report.Cause switch {
                HealthReportCause.CrashReport => !faulted.Contains(ProcessKey(entry)),
                HealthReportCause.HangReport  => hung.Add(ProcessKey(entry)),
                                            _ => true
            })
            .ToList();
    }

    private bool EndedCleanly(string bootId) =>
        journalctl([.. outputOptions, $"--output-fields={MessageIdField}", $"--boot={bootId}", "--lines=1"]) is not { } output ||
        string.IsNullOrWhiteSpace(output) ||
        LastMessageId(output) == JournalStoppedMessageId;

    private static string? Field(JsonElement root, string name)
    {
        if (!root.TryGetProperty(name, out JsonElement value)) {
            return null;
        }

        if (value.ValueKind == JsonValueKind.String) {
            return value.GetString();
        }

        if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() == 0) {
            return null;
        }

        JsonElement first = value[0];

        if (first.ValueKind == JsonValueKind.String) {
            return first.GetString();
        }

        if (first.ValueKind != JsonValueKind.Number) {
            return null;
        }

        byte[] bytes = new byte[value.GetArrayLength()];

        for (int i = 0; i < bytes.Length; i++) {
            bytes[i] = value[i].TryGetByte(out byte text) ? text : (byte)'?';
        }

        return Encoding.UTF8.GetString(bytes);
    }

    internal List<HealthReport> FindRestarts(DateTime cutoffUtc, List<string>? notes)
    {
        List<Boot>         boots = ParseBoots(journalctl([.. outputOptions, "--list-boots"]));
        List<HealthReport> found = [];

        for (int i = 1; i < boots.Count; i++) {
            // A clock that was wrong at boot can put a boot's first entry before the last one of the
            // boot before it.
            DateTime restartUtc = boots[i].FirstUtc > boots[i - 1].LastUtc
                ? boots[i].FirstUtc
                : boots[i - 1].LastUtc;

            if (restartUtc >= cutoffUtc && !EndedCleanly(boots[i - 1].Id)) {
                found.Add(new HealthReport {
                    TimeUtc = restartUtc, 
                    Cause   = HealthReportCause.UnexpectedRestart
                });
            }
        }

        notes?.Add($"journal: {boots.Count} boots listed, {found.Count} unexpected restarts");

        return found;
    }

    private static DateTime FromMicroseconds(long microseconds) =>
        DateTime.UnixEpoch.AddTicks(microseconds * TimeSpan.TicksPerMicrosecond);

    internal static string? LastMessageId(string output)
    {
        string? line = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault();

        if (line is null) {
            return null;
        }

        try {
            using JsonDocument document = JsonDocument.Parse(line);
            return Field(document.RootElement, MessageIdField);
        }
        catch (JsonException) {
            return null;
        }
    }

    internal static List<Boot> ParseBoots(string? output)
    {
        if (string.IsNullOrWhiteSpace(output)) {
            return [];
        }

        try {
            using JsonDocument document = JsonDocument.Parse(output);

            if (document.RootElement.ValueKind != JsonValueKind.Array) {
                return [];
            }

            SortedDictionary<int, Boot> boots = [];

            foreach (JsonElement boot in document.RootElement.EnumerateArray()) {
                if (boot.ValueKind == JsonValueKind.Object &&
                    boot.TryGetProperty("index", out JsonElement index) && index.TryGetInt32(out int number) &&
                    Field(boot, "boot_id") is { } id &&
                    boot.TryGetProperty("first_entry", out JsonElement first) && first.TryGetInt64(out long firstMicros) &&
                    boot.TryGetProperty("last_entry", out JsonElement last) && last.TryGetInt64(out long lastMicros)) {

                    boots[number] = new Boot(id, FromMicroseconds(firstMicros), FromMicroseconds(lastMicros));
                }
            }

            return [.. boots.Values];
        }
        catch (JsonException) {
            return [];
        }
    }

    internal static (string? Cursor, Entry? Entry) ParseLine(string line)
    {
        try {
            using JsonDocument document = JsonDocument.Parse(line);

            JsonElement root   = document.RootElement;
            string?     cursor = Field(root, CursorField);

            if (!long.TryParse(Field(root, "__REALTIME_TIMESTAMP"), out long micros) || Field(root, "_BOOT_ID") is not { } bootId) {
                return (cursor, null);
            }

            DateTime timeUtc = FromMicroseconds(micros);

            Entry? entry = Field(root, MessageIdField) switch {
                CoredumpMessageId => new Entry(
                    new HealthReport {
                        TimeUtc = timeUtc,
                        Cause   = HealthReportCause.CrashReport,
                        App     = Field(root, "COREDUMP_EXE") is { Length: > 0 } exe
                            ? Path.GetFileName(exe)
                            : Field(root, "COREDUMP_COMM") ?? string.Empty
                    },
                    bootId,
                    int.TryParse(Field(root, "COREDUMP_PID"), out int pid) ? pid : null),
                OomdKillMessageId => new Entry(
                    new HealthReport {
                        TimeUtc = timeUtc,
                        Cause   = HealthReportCause.OomKill,
                        App     = Field(root, "UNIT") ?? Field(root, "USER_UNIT") ?? string.Empty
                    },
                    bootId,
                    null),
                _ when Field(root, "_TRANSPORT") == KernelTransport && KernelReportParser.Parse(Field(root, "MESSAGE") ?? string.Empty, timeUtc) is { } parsed
                    => new Entry(parsed.Report, bootId, parsed.Pid),
                _ => null
            };

            return (cursor, entry);
        }
        catch (JsonException) {
            return (null, null);
        }
    }

    private static string ProcessKey(Entry entry) => $"{entry.BootId}/{entry.Pid}";

    public List<HealthReport> Read(
        DateTime      cutoffUtc,
        int           limit,
        bool          findRestarts,
        List<string>? notes)
    {
        long sinceSeconds = (long)(cutoffUtc - DateTime.UnixEpoch).TotalSeconds;

        List<string> arguments = [
            .. outputOptions,
            $"--output-fields={Fields}",
            cursor is null ? $"--since=@{sinceSeconds}" : $"--after-cursor={cursor}",
            $"_TRANSPORT={KernelTransport}",
            "+",
            $"MESSAGE_ID={CoredumpMessageId}",
            $"MESSAGE_ID={OomdKillMessageId}"
        ];

        int read = 0;

        if (journalctl(arguments) is not { } output) {
            notes?.Add("journal FAILED, journalctl didn't run");
        }
        else {
            foreach (string line in output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)) {
                (string? next, Entry? entry) = ParseLine(line);

                cursor = next ?? cursor;
                read++;

                if (entry != null) {
                    entries.Add(entry);
                }
            }
        }

        List<Entry> kept = Deduplicate(entries)
            .Where(entry => entry.Report.TimeUtc >= cutoffUtc)
            .TakeLast(limit)
            .ToList();

        entries.Clear();
        entries.AddRange(kept);

        notes?.Add($"journal: {read} entries read, {kept.Count} reports");

        restarts ??= findRestarts ? FindRestarts(cutoffUtc, notes) : [];

        return kept
            .Select(entry => entry.Report)
            .Concat(restarts.Where(restart => restart.TimeUtc >= cutoffUtc))
            .ToList();
    }
}
#endif
