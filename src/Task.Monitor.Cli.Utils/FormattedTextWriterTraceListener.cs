using System.Diagnostics;
using System.Globalization;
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
            fileName,
            maxFiles,
            prefix,
            extension);
    }

    private static bool IsFileFailure(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or ObjectDisposedException;

    private static void PruneOldLogs(
        string directory,
        string currentLog,
        int    maxFiles,
        string prefix,
        string extension)
    {
        try {
            string currentName = Path.GetFileName(currentLog);

            string[] expired = Directory.GetFiles(directory, $"{prefix}_*.{extension}")
                .Where(log => Path.GetFileName(log) != currentName)
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .ThenByDescending(log => log, StringComparer.Ordinal)
                .Skip(maxFiles - 1)
                .ToArray();

            foreach (string log in expired) {
                try {
                    File.Delete(log);
                }
                catch (Exception ex) {
                    ExceptionHelper.LogException(ex, $"Failed to delete {log}");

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
            next,
            maxFiles,
            prefix,
            extension);
    }

    private static string UseNextFileName(string prefix = "debug", string extension = "log") =>
        string.Create(CultureInfo.InvariantCulture, $"{prefix}_{DateTime.Now:yyyyMMdd_HHmmss_fff}.{extension}");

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
