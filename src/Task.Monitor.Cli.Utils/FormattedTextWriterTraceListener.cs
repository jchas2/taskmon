using System.Diagnostics;
using System.Text;

namespace Task.Monitor.Cli.Utils;

public class FormattedTextWriterTraceListener : TextWriterTraceListener
{
    private readonly long   maxBytes;
    private readonly int    maxFiles;
    private readonly string prefix;
    private readonly string extension;
    private readonly string directory;
    private readonly Lock   rollLock = new();
    private long            bytesWritten;

    private readonly Action<string>? onFileCreated;

    public FormattedTextWriterTraceListener(
        string          fileName,
        long            maxBytes,
        int             maxFiles,
        string          prefix,
        string          extension,
        Action<string>? onFileCreated = null)
        : base(fileName)
    {
        this.maxBytes  = maxBytes;
        this.maxFiles  = maxFiles;
        this.prefix    = prefix;
        this.extension = extension;

        this.onFileCreated = onFileCreated;

        directory = Path.GetDirectoryName(Path.GetFullPath(fileName)) ?? ".";
    }

    public override void Flush()
    {
        lock (rollLock) {
            try {
                base.Flush();
            }
            catch (Exception ex) when (IsFileFailure(ex)) { }
        }
    }

    private string FormatMessage(string? message) =>
        $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss.fff}] [{Thread.CurrentThread.ManagedThreadId}] : {message}";

    public static void Initialise(
        string          directory, 
        long            maxBytes, 
        int             maxFiles, 
        string          prefix        = "debug", 
        string          extension     = "log",
        Action<string>? onFileCreated = null)
    {
        if (!Directory.Exists(directory)) {
            throw new InvalidOperationException();
        }
        
        string fileName = Path.Combine(directory, UseNextFileName(prefix, extension));
        
        FormattedTextWriterTraceListener traceListener = new(
            fileName, 
            maxBytes, 
            maxFiles, 
            prefix, 
            extension,
            onFileCreated);

        Trace.Listeners.Add(traceListener);
        Trace.AutoFlush = true;

        if (onFileCreated != null) {
            // The base class creates the file on first use, and reading Writer counts as one.
            _ = traceListener.Writer;
            onFileCreated(fileName);
        }
        
        PruneOldLogs(
            directory,
            maxFiles,
            prefix,
            extension);
    }

    private static bool IsFileFailure(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or ObjectDisposedException;

    private static void PruneOldLogs(
        string directory,
        int    maxFiles,
        string prefix,
        string extension)
    {
        try {
            string[] segments = Directory.GetFiles(directory, $"{prefix}_*.{extension}");

            if (segments.Length <= maxFiles) {
                return;
            }

            Array.Sort(segments, StringComparer.Ordinal);

            for (int i = 0; i < segments.Length - maxFiles; i++) {
                try {
                    File.Delete(segments[i]);
                }
                catch (Exception ex) {
                    ExceptionHelper.LogException(ex, $"Failed to delete {segments[i]}");

                    if (ex is not IOException) {
                        Debug.Fail($"Failed PruneOldLogs: {ex}");
                    }
                }
            }
        }
        catch (Exception ex) {
            ExceptionHelper.LogException(ex);
            
            if (ex is not IOException) {
                Debug.Fail($"Failed PruneOldLogs: {ex}");
            }
        }
    }

    private void RollFile()
    {
        string       next = Path.Combine(directory, UseNextFileName(prefix, extension));
        StreamWriter nextWriter;

        bytesWritten = 0;

        try {
            nextWriter = new StreamWriter(next) {
                AutoFlush = true
            };
        }
        catch (Exception ex) when (IsFileFailure(ex)) {
            // Leave the current log open when the next one can't be created.
            return;
        }

        TextWriter? previous = Writer;
        Writer = nextWriter;

        try {
            previous?.Dispose();
        }
        catch (Exception ex) when (IsFileFailure(ex)) { }

        onFileCreated?.Invoke(next);

        PruneOldLogs(
            directory,
            maxFiles,
            prefix,
            extension);
    }

    private static string UseNextFileName(string prefix = "debug", string extension = "log") =>
        $"{prefix}_{DateTime.Now:yyyyMMdd_HHmmss_fff}.{extension}";

    public override void Write(string? message) => 
        WriteInternal(FormatMessage(message), newLine: false);

    private void WriteInternal(string formatted, bool newLine)
    {
        lock (rollLock) {
            long length = Encoding.UTF8.GetByteCount(formatted) + (newLine ? Environment.NewLine.Length : 0);

            if (bytesWritten > 0 && bytesWritten + length > maxBytes) {
                RollFile();
            }

            try {
                if (newLine) {
                    base.WriteLine(formatted);
                }
                else {
                    base.Write(formatted);
                }
            }
            catch (Exception ex) when (IsFileFailure(ex)) { }

            bytesWritten += length;
        }
    }

    public override void WriteLine(string? message) => 
        WriteInternal(FormatMessage(message), newLine: true);
}
