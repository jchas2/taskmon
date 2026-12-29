using System.Diagnostics;

namespace Task.Monitor.Cli.Utils.Tests;

public sealed partial class FormattedTextWriterTraceListenerTests : IDisposable
{
    private const string Prefix = "prune";

    private readonly string directory = Directory.CreateTempSubdirectory().FullName;

    public void Dispose()
    {
        foreach (FormattedTextWriterTraceListener listener in Trace.Listeners.OfType<FormattedTextWriterTraceListener>().ToList()) {
            Trace.Listeners.Remove(listener);
            listener.Dispose();
        }

        Directory.Delete(directory, recursive: true);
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
}
