#if __LINUX__
using System.Globalization;
using System.Text.Json.Nodes;
using Task.Monitor.System.Services.Health;

namespace Task.Monitor.System.Services.Tests.Health;

public sealed class JournalReportsTests
{
    private const string BootA = "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";
    private const string BootB = "bbbbbbbbbbbbbbbbbbbbbbbbbbbbbbbb";
    private const string BootC = "cccccccccccccccccccccccccccccccc";

    private static readonly DateTime nowUtc = new(
        2026,
        12,
        27,
        12,
        0,
        0,
        DateTimeKind.Utc);

    private readonly List<IReadOnlyList<string>> calls = [];

    [Fact]
    public void A_Boot_That_Ended_With_Journal_Stopped_Is_Not_A_Restart()
    {
        JournalReports journal = new(Fake(boots: Boots((BootA, -10, -5), (BootB, -4, 0)), lastMessageIds: new() { [BootA] = JournalReports.JournalStoppedMessageId }));

        Assert.Empty(journal.FindRestarts(nowUtc.AddHours(-24), null));
    }

    [Fact]
    public void A_Boot_That_Was_Cut_Off_Is_A_Restart_When_The_Next_Boot_Started()
    {
        JournalReports journal = new(Fake(boots: Boots((BootA, -10, -5), (BootB, -4, 0)), lastMessageIds: new() { [BootA] = "0000" }));

        HealthReport restart = Assert.Single(journal.FindRestarts(nowUtc.AddHours(-24), null));

        Assert.Equal(HealthReportCause.UnexpectedRestart, restart.Cause);
        Assert.Equal(nowUtc.AddHours(-4), restart.TimeUtc);
    }

    [Fact]
    public void A_Clock_Wrong_At_Boot_Dates_The_Restart_From_The_Boot_Before()
    {
        JournalReports journal = new(Fake(boots: Boots((BootA, -10, -5), (BootB, -2000, 0)), lastMessageIds: new() { [BootA] = "0000" }));

        Assert.Equal(nowUtc.AddHours(-5), Assert.Single(journal.FindRestarts(nowUtc.AddHours(-24), null)).TimeUtc);
    }

    [Fact]
    public void A_Coredump_Record_Names_The_Program_It_Ran()
    {
        (_, JournalReports.Entry? entry) = JournalReports.ParseLine(Line(
            -1,
            "c1",
            BootA,
            ("MESSAGE_ID", JournalReports.CoredumpMessageId),
            ("COREDUMP_EXE", "/usr/lib/firefox/firefox"),
            ("COREDUMP_COMM", "Isolated Web Co"),
            ("COREDUMP_PID", "4321")));

        Assert.NotNull(entry);
        Assert.Equal(HealthReportCause.CrashReport, entry.Report.Cause);
        Assert.Equal("firefox", entry.Report.App);
        Assert.Equal(4321, entry.Pid);
        Assert.Equal(BootA, entry.BootId);
    }

    [Fact]
    public void A_Coredump_Record_Without_A_Program_Names_The_Process() =>
        Assert.Equal("Isolated Web Co", JournalReports.ParseLine(Line(
            -1,
            "c1",
            BootA,
            ("MESSAGE_ID", JournalReports.CoredumpMessageId),
            ("COREDUMP_COMM", "Isolated Web Co"))).Entry?.Report.App);

    [Fact]
    public void A_Crash_The_Kernel_Reported_Drops_The_Coredump_Record_Of_The_Same_Process()
    {
        JournalReports.Entry fault    = Entry(
            HealthReportCause.AppError,
            BootA,
            100,
            -2);

        JournalReports.Entry record   = Entry(
            HealthReportCause.CrashReport,
            BootA,
            100,
            -1);

        JournalReports.Entry abort    = Entry(
            HealthReportCause.CrashReport,
            BootA,
            200,
            -1);

        JournalReports.Entry lastBoot = Entry(
            HealthReportCause.CrashReport,
            BootB,
            100,
            -1);

        Assert.Equal([fault, abort, lastBoot], JournalReports.Deduplicate([record, abort, lastBoot, fault]));
    }

    [Fact]
    public void A_Hung_Task_Counts_Once_While_It_Stays_Blocked()
    {
        JournalReports.Entry first  = Entry(
            HealthReportCause.HangReport,
            BootA,
            7,
            -10);

        JournalReports.Entry again  = Entry(
            HealthReportCause.HangReport,
            BootA,
            7,
            -8);

        JournalReports.Entry other  = Entry(
            HealthReportCause.HangReport,
            BootA,
            8,
            -8);

        Assert.Equal([first, other], JournalReports.Deduplicate([again, first, other]));
    }

    [Fact]
    public void A_Kernel_Message_Gives_Its_Report_And_The_Cursor()
    {
        (string? cursor, JournalReports.Entry? entry) = JournalReports.ParseLine(Kernel(-1, "c9", "sh[42]: segfault at 0 ip 0 sp 0 error 4 in libc.so.6[7f00+1000]"));

        Assert.Equal("c9", cursor);
        Assert.NotNull(entry);
        Assert.Equal(HealthReportCause.AppError, entry.Report.Cause);
        Assert.Equal("libc.so.6", entry.Report.Module);
        Assert.Equal(nowUtc.AddHours(-1), entry.Report.TimeUtc);
        Assert.Equal(42, entry.Pid);
    }

    [Fact]
    public void A_Message_From_A_Program_Is_Not_Read_As_The_Kernel_s() =>
        Assert.Null(JournalReports.ParseLine(Line(
            -1,
            "c1",
            BootA,
            ("_TRANSPORT", "journal"),
            ("MESSAGE", "sh[42]: segfault at 0 ip 0 sp 0 error 4"))).Entry);

    [Fact]
    public void A_Message_journalctl_Printed_As_Bytes_Is_Read_As_Text()
    {
        JsonObject line = Fields(-1, "c1", BootA);

        line["_TRANSPORT"] = "kernel";
        line["MESSAGE"]    = new JsonArray([.. "sh[42]: segfault at 0 ip 0 sp 0 error 4\u001b"u8.ToArray().Select(b => (JsonNode)b)]);

        Assert.Equal("sh", JournalReports.ParseLine(line.ToJsonString()).Entry?.Report.App);
    }

    [Fact]
    public void A_Restart_Before_The_Cutoff_Is_Not_Looked_Into()
    {
        JournalReports journal = new(Fake(boots: Boots((BootA, -100, -90), (BootB, -80, 0)), lastMessageIds: new() { [BootA] = "0000" }));

        Assert.Empty(journal.FindRestarts(nowUtc.AddHours(-24), null));
        Assert.DoesNotContain(calls, call => call.Contains($"--boot={BootA}"));
    }

    [Fact]
    public void A_Unit_systemd_oomd_Killed_Is_Named()
    {
        Assert.Equal("app-gnome-firefox-1234.scope", JournalReports.ParseLine(Line(
            -1,
            "c1",
            BootA,
            ("MESSAGE_ID", JournalReports.OomdKillMessageId),
            ("USER_UNIT", "app-gnome-firefox-1234.scope"))).Entry?.Report.App);

        Assert.Equal(HealthReportCause.OomKill, JournalReports.ParseLine(Line(
            -1,
            "c1",
            BootA,
            ("MESSAGE_ID", JournalReports.OomdKillMessageId),
            ("UNIT", "user@1000.service"))).Entry?.Report.Cause);
    }

    private static string Boots(params (string Id, int FirstHours, int LastHours)[] boots)
    {
        JsonArray list = [];

        for (int i = 0; i < boots.Length; i++) {
            list.Add(new JsonObject {
                ["index"]       = i - boots.Length + 1,
                ["boot_id"]     = boots[i].Id,
                ["first_entry"] = Micros(boots[i].FirstHours),
                ["last_entry"]  = Micros(boots[i].LastHours)
            });
        }

        // Listed newest first, as the index alone gives the order.
        return new JsonArray([.. list.Reverse().Select(boot => boot!.DeepClone())]).ToJsonString();
    }

    [Fact]
    public void Boots_Are_Read_In_Order_And_A_Table_Gives_None()
    {
        // Boots lists them newest first.
        List<JournalReports.Boot> boots = JournalReports.ParseBoots(Boots((BootA, -10, -5), (BootB, -4, 0)));

        Assert.Equal([BootA, BootB], boots.Select(boot => boot.Id));
        Assert.Equal(nowUtc.AddHours(-10), boots[0].FirstUtc);
        Assert.Equal(nowUtc.AddHours(-5), boots[0].LastUtc);
        Assert.Empty(JournalReports.ParseBoots("IDX BOOT ID FIRST ENTRY LAST ENTRY\n  0 aaaa Sun 2026-12-27 LAST"));
        Assert.Empty(JournalReports.ParseBoots(null));
    }

    private static JournalReports.Entry Entry(
        HealthReportCause cause,
        string            bootId,
        int               pid,
        int               hours) =>
        new(new HealthReport { TimeUtc = nowUtc.AddHours(hours), Cause = cause }, bootId, pid);

    [Fact]
    public void Every_Read_After_The_First_Starts_After_The_Last_Entry_Read()
    {
        Queue<string> outputs = new([
            Kernel(-3, "c1", "INFO: task a:1 blocked for more than 120 seconds.") + "\n" + Kernel(-2, "c2", "Started something."),
            Kernel(-1, "c3", "INFO: task b:2 blocked for more than 120 seconds.")
        ]);

        JournalReports journal = new(Fake(reads: outputs));

        Assert.Single(journal.Read(
            nowUtc.AddHours(-24),
            10,
            findRestarts: false,
            null));

        Assert.Equal(2, journal.Read(
            nowUtc.AddHours(-24),
            10,
            findRestarts: false,
            null).Count);

        IReadOnlyList<string>[] reads = calls.Where(call => call.Contains("+")).ToArray();

        long since = (long)(nowUtc.AddHours(-24) - DateTime.UnixEpoch).TotalSeconds;

        Assert.Contains($"--since=@{since}", reads[0]);
        Assert.Contains("--after-cursor=c2", reads[1]);
        Assert.Contains("_TRANSPORT=kernel", reads[0]);
        Assert.Contains($"MESSAGE_ID={JournalReports.CoredumpMessageId}", reads[0]);
        Assert.Contains($"MESSAGE_ID={JournalReports.OomdKillMessageId}", reads[0]);
    }

    private Func<IReadOnlyList<string>, string?> Fake(
        string?                     boots          = null,
        Dictionary<string, string>? lastMessageIds = null,
        Queue<string>?              reads          = null) =>
        arguments => {
            calls.Add(arguments);

            if (arguments.Contains("--list-boots")) {
                return boots;
            }

            if (arguments.FirstOrDefault(argument => argument.StartsWith("--boot=", StringComparison.Ordinal)) is { } boot) {
                return lastMessageIds?.TryGetValue(boot["--boot=".Length..], out string? id) == true
                    ? Line(
                        0,
                        "last",
                        boot["--boot=".Length..],
                        ("MESSAGE_ID", id))
                    : string.Empty;
            }

            return reads is { Count: > 0 } ? reads.Dequeue() : string.Empty;
        };

    private static JsonObject Fields(int hours, string cursor, string bootId) =>
        new() {
            ["__CURSOR"]             = cursor,
            ["__REALTIME_TIMESTAMP"] = Micros(hours).ToString(CultureInfo.InvariantCulture),
            ["_BOOT_ID"]             = bootId
        };

    private static string Kernel(int hours, string cursor, string message) =>
        Line(
            hours,
            cursor,
            BootC,
            ("_TRANSPORT", "kernel"),
            ("MESSAGE", message));

    [Fact]
    public void LastMessageId_Reads_The_Last_Entry() =>
        Assert.Equal("abc", JournalReports.LastMessageId(Line(
            0,
            "c1",
            BootA,
            ("MESSAGE_ID", "xyz")) + "\n" + Line(
                0,
                "c2",
                BootA,
                ("MESSAGE_ID", "abc"))));

    private static string Line(
        int                                 hours,
        string                              cursor,
        string                              bootId,
        params (string Key, string Value)[] fields)
    {
        JsonObject line = Fields(hours, cursor, bootId);

        foreach ((string key, string value) in fields) {
            line[key] = value;
        }

        return line.ToJsonString();
    }

    private static long Micros(int hours) =>
        (nowUtc.AddHours(hours) - DateTime.UnixEpoch).Ticks / TimeSpan.TicksPerMicrosecond;

    [Fact]
    public void Only_The_Newest_Reports_Since_The_Cutoff_Are_Kept()
    {
        Queue<string> outputs = new([string.Join(
            "\n",
            Kernel(-30, "c1", "INFO: task old:1 blocked for more than 120 seconds."),
            Kernel(-3, "c2", "INFO: task a:2 blocked for more than 120 seconds."),
            Kernel(-2, "c3", "INFO: task b:3 blocked for more than 120 seconds."),
            Kernel(-1, "c4", "INFO: task c:4 blocked for more than 120 seconds."))]);

        JournalReports journal = new(Fake(reads: outputs));

        Assert.Equal(["b", "c"], journal.Read(
            nowUtc.AddHours(-24),
            2,
            findRestarts: false,
            null).Select(report => report.App));
    }

    [Fact]
    public void Restarts_Are_Looked_For_Once_And_Only_When_Asked()
    {
        JournalReports journal = new(Fake(boots: Boots((BootA, -10, -5), (BootB, -4, 0)), lastMessageIds: new() { [BootA] = "0000" }));

        Assert.Empty(new JournalReports(Fake(boots: Boots((BootA, -10, -5), (BootB, -4, 0)))).Read(
            nowUtc.AddHours(-24),
            10,
            findRestarts: false,
            null));

        calls.Clear();

        Assert.Single(journal.Read(
            nowUtc.AddHours(-24),
            10,
            findRestarts: true,
            null));

        Assert.Single(journal.Read(
            nowUtc.AddHours(-24),
            10,
            findRestarts: true,
            null));

        Assert.Single(calls, call => call.Contains("--list-boots"));
    }

    [Fact]
    public void Unreadable_Lines_Are_Skipped() =>
        Assert.Equal((null, null), JournalReports.ParseLine("{not json"));
}
#endif
