using System.Diagnostics;
using System.Reflection;
using Task.Monitor.Cli.Utils;
using Task.Monitor.Configuration;
using Task.Monitor.Internal.Abstractions;
using Task.Monitor.Resources;
using Task.Monitor.System;
using Task.Monitor.System.Services;

namespace Task.Monitor;

class Program
{
    internal const int ExitSuccess                = 0;
    internal const int ExitFailure                = 1;
    private const int  UnhandledExceptionExitCode = 2;
    private const int  DebugWait                  = 3000;

    private static int Main(string[] args)
    {
#if __LINUX__
        IcuFallback.Apply();
#endif
        UiLanguage.Apply();

        AppDomain.CurrentDomain.ProcessExit += (sender, eventArgs) => {
            RestoreConsole();
        };
        
        AppDomain.CurrentDomain.UnhandledException += (sender, eventArgs) => {
            ExceptionHelper.HandleUnhandledException(eventArgs);
            Environment.Exit(UnhandledExceptionExitCode);
        };

        TaskScheduler.UnobservedTaskException += (sender, eventArgs) => {
            ExceptionHelper.HandleUnhandledException(new UnhandledExceptionEventArgs(eventArgs.Exception, isTerminating: true));
            eventArgs.SetObserved();
            Environment.Exit(UnhandledExceptionExitCode);
        };        
        
        Console.CancelKeyPress += (sender, args) => {
            Trace.WriteLine("Ctrl+C or Ctrl+Break signalled");
            RestoreConsole();
        };

        if (args.Any(arg => arg.Equals("--debug", StringComparison.CurrentCultureIgnoreCase))) {
            OutputWriter.Out.WriteLine($"Waiting for debugger attach to Pid {Environment.ProcessId}");
            
            while (!Debugger.IsAttached) {
                Thread.Sleep(DebugWait);
            }
            
            Debugger.Break();
        }
        
        // CI tooling relies on this switch, resolve early.
        if (args.Any(arg => arg == "-v" || arg.Equals("--version", StringComparison.CurrentCultureIgnoreCase))) {
            var version = Assembly.GetExecutingAssembly()
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()
                ?.InformationalVersion ?? "Unknown";
            Console.WriteLine($"{Configuration.Constants.AppName} version {version}");
            return ExitSuccess;
        }

        try {
            ServiceController serviceController = new();
            FileSystem fileSystem               = new();
            SystemTerminal terminal             = new();

            TaskMonApp.InitialiseLog(fileSystem);
            AppConfig appConfig = new(fileSystem);

            RunContext runContext = new(
                serviceController,
                fileSystem,
                terminal,
                appConfig);

            TaskMonApp app = new(runContext);
            return app.Run(args);
        }
        catch (Exception e) {
            ExceptionHelper.HandleUnhandledException(new UnhandledExceptionEventArgs(e, isTerminating: true));
            Environment.Exit(UnhandledExceptionExitCode);
        }
        
        return ExitSuccess;
    }

    private static void RestoreConsole()
    {
        if (Console.IsOutputRedirected) {
            return;
        }

        try {
            Console.CursorVisible = true;
            ConsoleEx.RestoreScreenBuffer();
        }
        catch (IOException ex) {
            ExceptionHelper.LogException(ex);
        }
    }
}
