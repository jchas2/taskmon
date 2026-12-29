#if __LINUX__
using System.ComponentModel;
using System.Diagnostics;
using Task.Monitor.Cli.Utils;

namespace Task.Monitor.System.Services.Common;

// Runs one of the system's own tools, such as modinfo, and returns what it printed. Its output and
// errors are read on threads of their own, so a full pipe can't stall it and a busy thread pool
// can't hold it up, and the timeout holds even if the tool never closes its output. Its input is
// closed rather than left on the terminal, so .NET doesn't take the terminal out of the screen's
// raw mode while the tool runs.
internal static class ExternalCommand
{
    internal const int DefaultTimeoutMs = 5000;

    // The first of these paths that exists, as tools sit in /usr/sbin on one distribution and
    // /usr/bin on another.
    internal static string? Find(params string[] paths) => paths.FirstOrDefault(File.Exists);

    // Null if the tool couldn't be started or ran past the timeout. A tool that exits with an error
    // still gives its output: modinfo reports each module it can't find and goes on with the rest.
    internal static string? Run(string program, IReadOnlyList<string> arguments, int timeoutMs = DefaultTimeoutMs)
    {
        string name = Path.GetFileName(program);

        try {
            using global::System.Diagnostics.Process process = new() {
                StartInfo = new ProcessStartInfo {
                    FileName               = program,
                    RedirectStandardInput  = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError  = true,
                    UseShellExecute        = false,
                    CreateNoWindow         = true
                }
            };

            foreach (string argument in arguments) {
                process.StartInfo.ArgumentList.Add(argument);
            }

            if (!process.Start()) {
                Trace.WriteLine($"{name} FAILED, it didn't start");
                return null;
            }

            process.StandardInput.Close();

            string? output = null;
            string? errors = null;

            Thread outputReader = StartReader(process.StandardOutput, $"{name} output", text => output = text);
            Thread errorReader  = StartReader(process.StandardError, $"{name} errors", text => errors = text);

            if (!process.WaitForExit(timeoutMs) || !outputReader.Join(timeoutMs)) {
                process.Kill(entireProcessTree: true);
                Trace.WriteLine($"{name} FAILED, still running after {timeoutMs} ms");
                return null;
            }

            if (process.ExitCode != 0 && errorReader.Join(timeoutMs)) {
                Trace.WriteLine($"{name} exited with {process.ExitCode}: {errors?.Split('\n', 2)[0].Trim()}");
            }

            return output;
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or IOException) {
            ExceptionHelper.LogException(ex, $"{name} FAILED to run");
            return null;
        }
    }

    private static Thread StartReader(StreamReader reader, string name, Action<string> done)
    {
        Thread thread = new(() => done(reader.ReadToEnd())) {
            IsBackground = true,
            Name         = name
        };

        thread.Start();
        return thread;
    }
}
#endif
