using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Task.Monitor.Actions;
using Task.Monitor.Cli.Utils;
using Task.Monitor.Configuration;
using Task.Monitor.Internal.Abstractions;
using Task.Monitor.Resources;
using Task.Monitor.System;
using Task.Monitor.System.Services;
using Task.Monitor.System.Services.Cpu;

namespace Task.Monitor;

public sealed class TaskMonApp(RunContext runContext)
{
    private static string CultureName(CultureInfo culture) =>
        string.IsNullOrEmpty(culture.Name) ? "invariant" : culture.Name;

    internal static void InitialiseLog(IFileSystem fileSystem)
    {
        string? logPath = AppConfig.GetDefaultLogPath(fileSystem);

        if (!string.IsNullOrEmpty(logPath)) {
            if (fileSystem.DirectoryExists(logPath)) {
                FormattedTextWriterTraceListener.Initialise(
                    logPath,
                    maxBytes: 2 * 1024 * 1024,
                    maxFiles: 16,
                    Configuration.Constants.AppName,
                    onFileCreated: PathPermissions.EnsureUserOwnership);
            }
        }

        Trace.WriteLine($"{Configuration.Constants.AppName} started.");
        Trace.WriteLine($"{Configuration.Constants.AppName} version = {AssemblyVersionInfo.GetVersion()}");
        Trace.WriteLine($"Running as root = {SystemInfo.IsRunningAsRoot()}");
        Trace.WriteLine($"CPU = {CpuService.GetCpuName()}");
        Trace.WriteLine($"OS Version = {SystemInfo.GetOsVersion()}");
#if __LINUX__
        Trace.WriteLine($"ICU library found = {!IcuFallback.IsActive}");
#endif
        Trace.WriteLine($"Log Path = {logPath ?? string.Empty}");
        Trace.WriteLine(new string('-', 10));
    }

    private void InitialiseProcess()
    {
        Trace.WriteLine($"{TerminalCapabilities.ColourModeEnvVar} = {Environment.GetEnvironmentVariable(TerminalCapabilities.ColourModeEnvVar)}");
        Trace.WriteLine($"{UiLanguage.UiLanguageEnvVar} = {Environment.GetEnvironmentVariable(UiLanguage.UiLanguageEnvVar) ?? string.Empty}");

        if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) {
            Trace.WriteLine($"WT_SESSION = {Environment.GetEnvironmentVariable("WT_SESSION") ?? string.Empty}");
            Trace.WriteLine($"Host is legacy conhost window = {SystemTerminal.IsLegacyConsoleHost}");
        }
        else {
            Trace.WriteLine($"TERM = {Environment.GetEnvironmentVariable("TERM") ?? string.Empty}");
            Trace.WriteLine($"TERM_PROGRAM = {Environment.GetEnvironmentVariable("TERM_PROGRAM") ?? string.Empty}");
            Trace.WriteLine($"COLORTERM = {Environment.GetEnvironmentVariable("COLORTERM") ?? string.Empty}");
        }

        Trace.WriteLine($"Host is modern terminal = {TerminalCapabilities.IsModernTerminal(Environment.GetEnvironmentVariable)}");
        Trace.WriteLine($"Drawing capabilities = {SystemTerminal.DetectDrawingCapabilities()}");
        Trace.WriteLine(new string('-', 10));
            
        string? configPath = runContext.AppConfig.DefaultConfigFilePath;
            
        // Resolve AppConfig from disk. If this fails, AppConfig is designed to work with in-memory defaults.
        if (!string.IsNullOrEmpty(configPath)) {
            if (runContext.FileSystem.FileExists(configPath)) {
                Trace.WriteLine($"Loading config from {configPath}.");

                // Nothing has changed yet, so this save can only add keys the file doesn't have.
                if (runContext.AppConfig.TryLoad(configPath)) {
                    _ = runContext.AppConfig.TrySave(configPath);
                }
            }
            else {
                Trace.WriteLine($"Saving initial config to {configPath}.");
                _ = runContext.AppConfig.TrySave(configPath);
            }

            string configStr = runContext.AppConfig.ToString();
            Trace.WriteLine($"Config = \n{configStr}");
        }
        else {
            Trace.WriteLine($"Unresolved config path, running with default in-memory AppConfig.");
        }

        UiLanguage.Apply(runContext.AppConfig.UiLanguage);

        Trace.WriteLine($"{Configuration.Constants.Keys.UiLanguage} = {runContext.AppConfig.UiLanguage}");
        Trace.WriteLine($"UI culture = {CultureName(CultureInfo.CurrentUICulture)}, region culture = {CultureName(CultureInfo.CurrentCulture)}");
    }
    
    internal bool ProcessArgs(string[] args, out List<IAction> actions)
    {
        actions = new List<IAction>();
        bool result = true;
        
        string? ExtractArg(Func<string ,bool> predicate) => 
            args.Select((arg, index) => new { arg, index })
                .Where(param => predicate.Invoke(param.arg))
                .Select(param => args.ElementAtOrDefault(param.index + 1))
                .FirstOrDefault();

        string? pidArg     = ExtractArg(arg => arg == "--pid");
        string? userArg    = ExtractArg(arg => arg == "-u" || arg == "--username");
        string? processArg = ExtractArg(arg => arg == "-p" || arg == "--process");
        string? delayArg   = ExtractArg(arg => arg == "-d" || arg == "--delay");
        string? themeArg   = ExtractArg(arg => arg == "-t" || arg == "--theme");
        string? langArg    = ExtractArg(arg => arg == "--lang");

        if (!string.IsNullOrEmpty(pidArg)) {
            if (int.TryParse(pidArg, out int pid)) {
                runContext.AppConfig.FilterPid = pid;
            }
            else {
                OutputWriter.Error.WriteLine($"{Configuration.Constants.AppName}: bad pid arg: {pidArg}");
                result = false;
            }
        }

        if (!string.IsNullOrEmpty(userArg)) {
            runContext.AppConfig.FilterUserName = userArg;
        }

        if (!string.IsNullOrEmpty(processArg)) {
            runContext.AppConfig.FilterProcess = processArg;
        }

        if (!string.IsNullOrEmpty(delayArg)) {
            if (int.TryParse(delayArg, out int delay) && delay >= WorkerService.MinimumDelayInMilliseconds) {
                runContext.AppConfig.DelayInMilliseconds = delay;
            }
            else {
                OutputWriter.Error.WriteLine($"{Configuration.Constants.AppName}: bad delay arg: {delayArg}");
                result = false;
            }
        }


        if (!string.IsNullOrEmpty(themeArg)) {
            Theme? defaultTheme =
                runContext.AppConfig.Themes.FirstOrDefault(t =>
                    t.Name.Equals(themeArg, StringComparison.CurrentCultureIgnoreCase));

            if (defaultTheme != null) {
                runContext.AppConfig.Theme = defaultTheme;
            }
            else {
                OutputWriter.Error.WriteLine($"{Configuration.Constants.AppName}: bad theme arg: {themeArg}");
                result = false;
            }
        }

        // Ensures usage text and the app are both in the chosen language.
        if (!string.IsNullOrEmpty(langArg)) {
            if (UiLanguage.Find(langArg) is { } choice) {
                actions.Add(new SetLanguageAction(choice.Code));
            }
            else {
                OutputWriter.Error.WriteLine($"{Configuration.Constants.AppName}: bad lang arg: {langArg}");
                result = false;
            }
        }

        bool isGpuOnly = args.Contains("--gpu-only");
        bool isCpuOnly = !isGpuOnly && args.Contains("--cpu-only");
        
        if (isGpuOnly || isCpuOnly) {
            string layoutName = isGpuOnly
                ? Configuration.Constants.Sections.LayoutGpuOnly
                : Configuration.Constants.Sections.LayoutCpuOnly;

            SummaryControlLayout? layout = runContext.AppConfig.Layouts.FirstOrDefault(l =>
                    l.Name.Equals(layoutName, StringComparison.CurrentCultureIgnoreCase));

            if (layout != null) {
                runContext.AppConfig.DefaultLayout = layout;
            }
            else {
                OutputWriter.Error.WriteLine($"{Configuration.Constants.AppName}: Layout {layoutName} not found");
                result = false;
            }
        }
        
        if (!result || args.Any(arg => arg == "-h" || arg == "--help")) {
            actions.Add(new ShowUsageAction());
            return result;
        }

        if (result && args.Any(arg => arg == "--theme-help")) {
            actions.Add(new ThemeHelpAction(runContext));
        }

        if (result && args.Any(arg => arg == "--lang-help")) {
            actions.Add(new LanguageHelpAction());
        }

        if (result && actions.All(action => action is SetLanguageAction)) {
            if (!runContext.Terminal.IsRedirected) {
                actions.Add(new RunAppAction(runContext));
            }
            else {
                OutputWriter.Error.WriteLine($"{Configuration.Constants.AppName}: interactive view needs a terminal; run it without redirecting stdin/stdout");
                result = false;
            }
        }

        return result;
    }
    
    public int Run(string[] args)
    {
        int exitCode               = Program.ExitSuccess;
        string? terminalColourMode = Environment.GetEnvironmentVariable(TerminalCapabilities.ColourModeEnvVar);

        if (string.IsNullOrEmpty(terminalColourMode)) {
            Environment.SetEnvironmentVariable(TerminalCapabilities.ColourModeEnvVar, $"{ColourMode.Auto}");
        }
        
        InitialiseProcess();
        
        if (!ProcessArgs(args, out List<IAction> actions)) {
            return Program.ExitFailure;
        }

        foreach (IAction action in actions) {
            Trace.WriteLine($"Invoking action {action.GetType()}");
            exitCode = action.Run();
            
            if (exitCode != Program.ExitSuccess) {
                return exitCode;
            }
        }

        return exitCode;
    }
}
