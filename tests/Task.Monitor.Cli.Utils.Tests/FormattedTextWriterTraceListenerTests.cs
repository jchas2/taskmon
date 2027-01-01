using System.Diagnostics;
using System.Globalization;

namespace Task.Monitor.Cli.Utils.Tests;

public sealed partial class FormattedTextWriterTraceListenerTests : IDisposable
{
    private sealed class FaultyWriter : StringWriter
    {
        public bool Failing { get; set; } = true;

        public override void Flush() => ThrowIfFailing();

        private void ThrowIfFailing()
        {
            if (Failing) {
                throw new IOException("No space left on device");
            }
        }

        public override void WriteLine(string? value)
        {
            ThrowIfFailing();
            base.WriteLine(value);
        }
    }

    private const string Prefix = "prune";

    private readonly string directory = Directory.CreateTempSubdirectory().FullName;

    private FormattedTextWriterTraceListener CreateListener(string prefix) => new(
        FirstLog,
        maxBytes: 80,
        maxFiles: 4,
        prefix,
        extension: "log");

    private string CreateOldLog(string stamp, TimeSpan age)
    {
        string path = Path.Combine(directory, $"{Prefix}_{stamp}.log");

        File.WriteAllText(path, string.Empty);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow - age);

        return path;
    }

    public void Dispose()
    {
        foreach (FormattedTextWriterTraceListener listener in Trace.Listeners.OfType<FormattedTextWriterTraceListener>().ToList()) {
            Trace.Listeners.Remove(listener);
            listener.Dispose();
        }

        Directory.Delete(directory, recursive: true);
    }

    private string FirstLog => Path.Combine(directory, $"{Prefix}_first.log");

    [Fact]
    public void Flush_Ignores_A_Failed_Write()
    {
        using FormattedTextWriterTraceListener listener = CreateListener(Prefix);
        listener.Writer = new FaultyWriter();

        Assert.Null(Record.Exception(listener.Flush));
    }

    private string Initialise(int maxFiles)
    {
        string log = string.Empty;

        FormattedTextWriterTraceListener.Initialise(
            directory,
            maxBytes: 1024 * 1024,
            maxFiles,
            Prefix,
            onFileCreated: path => log = path);

        return log;
    }

    [Fact]
    public void Initialise_Deletes_The_Logs_Written_Longest_Ago()
    {
        // The names sort the other way round.
        string newest = CreateOldLog("20200101_000000_000", age: TimeSpan.FromHours(1));
        string oldest = CreateOldLog("20200102_000000_000", age: TimeSpan.FromHours(2));

        string log = Initialise(maxFiles: 2);

        Assert.False(File.Exists(oldest));
        Assert.Equal(new[] { newest, log }.Order(), Directory.GetFiles(directory).Order());
    }

    [Fact]
    public void Initialise_Keeps_The_New_Log_When_Older_Ones_Sort_After_It()
    {
        CreateOldLog("99990101_000000_000", age: TimeSpan.FromHours(2));
        CreateOldLog("99990102_000000_000", age: TimeSpan.FromHours(1));

        string log = Initialise(maxFiles: 2);

        Assert.True(File.Exists(log));
        Assert.Equal(2, Directory.GetFiles(directory).Length);
    }

    [Theory]
    [InlineData("en-US")]
    [InlineData("fa-IR")]
    [InlineData("th-TH")]
    public void Initialise_Names_The_Log_The_Same_Way_In_Every_Culture(string culture)
    {
        CultureInfo previous = CultureInfo.CurrentCulture;

        try {
            CultureInfo.CurrentCulture = new CultureInfo(culture);

            string stamp = Path.GetFileNameWithoutExtension(Initialise(maxFiles: 2))[(Prefix.Length + 1)..];

            DateTime created = DateTime.ParseExact(
                stamp,
                "yyyyMMdd_HHmmss_fff",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None);

            Assert.InRange(created, DateTime.Now.AddDays(-1), DateTime.Now.AddDays(1));
        }
        finally {
            CultureInfo.CurrentCulture = previous;
        }
    }

    [Fact]
    public void Initialise_Reports_The_Log_Once_It_Exists()
    {
        List<(string Path, bool Exists)> created = [];

        FormattedTextWriterTraceListener.Initialise(
            directory,
            maxBytes: 1024 * 1024,
            maxFiles: 4,
            Prefix,
            onFileCreated: path => created.Add((path, File.Exists(path))));

        (string log, bool exists) = Assert.Single(created);

        Assert.True(exists);
        Assert.Equal(Assert.Single(Directory.GetFiles(directory)), log);
    }

    [Fact]
    public void WriteLine_Keeps_The_Current_Log_When_The_Next_One_Cannot_Be_Created()
    {
        // The folder in the prefix doesn't exist, so every new log fails to open.
        using (FormattedTextWriterTraceListener listener = CreateListener(Path.Combine("missing", Prefix))) {
            foreach (char c in "abc") {
                Assert.Null(Record.Exception(() => listener.WriteLine(new string(c, 60))));
            }
        }

        string[] lines = File.ReadAllLines(FirstLog);

        Assert.Equal(3, lines.Length);
        Assert.EndsWith("ccc", lines[2]);
    }

    [Fact]
    public void WriteLine_Keeps_The_New_Log_When_Older_Ones_Sort_After_It()
    {
        for (int day = 1; day <= 4; day++) {
            CreateOldLog($"9999010{day}_000000_000", age: TimeSpan.FromHours(day));
        }

        List<string> created = [];

        using FormattedTextWriterTraceListener listener = new(
            FirstLog,
            maxBytes: 80,
            maxFiles: 4,
            Prefix,
            extension: "log",
            onFileCreated: created.Add);

        listener.WriteLine(new string('a', 60));
        listener.WriteLine(new string('b', 60));

        Assert.True(File.Exists(Assert.Single(created)));
        Assert.Equal(4, Directory.GetFiles(directory).Length);
    }

    [Fact]
    public void WriteLine_Reports_Each_New_Log_When_One_Is_Full()
    {
        List<(string Path, bool Exists)> created = [];

        using FormattedTextWriterTraceListener listener = new(
            Path.Combine(directory, $"{Prefix}_first.log"),
            maxBytes: 80,
            maxFiles: 4,
            Prefix,
            extension: "log",
            onFileCreated: path => created.Add((path, File.Exists(path))));

        listener.WriteLine(new string('a', 60));
        Assert.Empty(created);

        listener.WriteLine(new string('b', 60));

        (string log, bool exists) = Assert.Single(created);

        Assert.True(exists);
        Assert.NotEqual(Path.Combine(directory, $"{Prefix}_first.log"), log);
    }

    [Fact]
    public void WriteLine_Resumes_After_A_Failed_Write()
    {
        using FormattedTextWriterTraceListener listener = CreateListener(Prefix);
        FaultyWriter writer = new();
        listener.Writer     = writer;

        Assert.Null(Record.Exception(() => listener.WriteLine("lost")));

        writer.Failing = false;
        listener.WriteLine("kept");

        Assert.DoesNotContain("lost", writer.ToString());
        Assert.Contains("kept", writer.ToString());
    }
}
