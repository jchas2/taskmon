#if __WIN32__
using System.Diagnostics;
using Task.Monitor.Tests.Common;

namespace Task.Monitor.Cli.Utils.Tests;

public sealed class FormattedTextWriterTraceListenerTests : IDisposable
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

    // The oldest log can belong to a taskmon that is still running, which holds it open. Windows
    // won't delete an open file, so pruning leaves it for a later start.
    [Fact]
    public void Initialise_Skips_An_Old_Log_That_Is_Still_Open()
    {
        string[] logs = Enumerable.Range(1, 3)
            .Select(day => Path.Combine(directory, $"{Prefix}_2020010{day}_000000_000.log"))
            .ToArray();

        foreach (string log in logs) {
            File.WriteAllText(log, string.Empty);
        }

        using TraceCapture capture = new();

        using (new FileStream(logs[0], FileMode.Open, FileAccess.Read, FileShare.Read)) {
            FormattedTextWriterTraceListener.Initialise(directory, maxBytes: 1024, maxFiles: 1, Prefix);
        }

        Assert.True(File.Exists(logs[0]));
        Assert.False(File.Exists(logs[1]));
        Assert.Single(capture.LinesContaining($"Context = Failed to delete {logs[0]}"));
    }
}
#endif
