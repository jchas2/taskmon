using System.Diagnostics;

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
