using Task.Monitor.Cli.Utils;
using Task.Monitor.Gui;
using Task.Monitor.System;
using Task.Monitor.System.Controls;
using Task.Monitor.System.Screens;
using Task.Monitor.System.Services.Cpu;
using Task.Monitor.System.Services.Disk;
using Task.Monitor.System.Services.DiskSpace;
using Task.Monitor.System.Services.Drivers;
using Task.Monitor.System.Services.Gpu;
using Task.Monitor.System.Services.Health;
using Task.Monitor.System.Services.InstalledApps;
#if __APPLE__
using Task.Monitor.System.Services.LaunchdServices;
#endif
using Task.Monitor.System.Services.Memory;
using Task.Monitor.System.Services.Network;
using Task.Monitor.System.Services.Power;
using Task.Monitor.System.Services.Soc;
using Task.Monitor.System.Services.Startup;
#if __LINUX__
using Task.Monitor.System.Services.SystemdServices;
#endif
using Task.Monitor.System.Services.Thermal;
#if __WIN32__
using Task.Monitor.System.Services.WindowsServices;
#endif
using ProcessService = Task.Monitor.System.Services.Process.ProcessService;

namespace Task.Monitor.Actions;

public sealed class RunAppAction(RunContext runContext) : IAction
{
    public int Run()
    {
        ConsoleEx.SetAlternateScreenBuffer();
        Control.FocusSelectionColour = runContext.AppConfig.Theme.FocusSelectionColour;
        Control.DrawingCapabilities  = SystemTerminal.DetectDrawingCapabilities();

        runContext.ServiceController
            .AddService(new CpuService())
            .AddService(new MemoryService())
            .AddService(new GpuService())
            .AddService(new DiskService())
            .AddService(new DiskSpaceService())
            .AddService(new NetworkService())
            .AddService(new ProcessService())
            .AddService(new StartupService())
            .AddService(new InstalledAppsService())
#if __WIN32__
            .AddService(new WindowsServicesService())
#elif __APPLE__
            .AddService(new LaunchdServicesService())
#elif __LINUX__
            .AddService(new SystemdServicesService())
#endif
            .AddService(new DriversService())
#if __APPLE__
            .AddService(new SocService())
#endif
            .AddService(new ThermalService())
            .AddService(new PowerService())
            .AddService(new HealthService());

        runContext.ServiceController.GetService<ProcessService>().IrixMode  = runContext.AppConfig.UseIrixReporting;
        runContext.ServiceController.GetService<HealthService>().Thresholds = runContext.AppConfig.HealthThresholds;
        runContext.ServiceController.GetService<HealthService>().EventStore = runContext.AppConfig.DefaultEventsPath is { } eventsPath
            ? new HealthEventStore(runContext.FileSystem, eventsPath)
            : null;
        runContext.ServiceController.SetSamplingDelay(runContext.AppConfig.DelayInMilliseconds);

        ScreenApplication screenApp = new(runContext.Terminal);
        MainScreen2 mainScreen      = new(runContext, screenApp);

        screenApp
            .RegisterScreen(mainScreen)
            .RegisterScreen(new HelpScreen(runContext))
            .RegisterScreen(new SetupScreen(runContext, screenApp))
            .RegisterScreen(new AboutScreen(runContext))
            .RegisterScreen(new LayoutDesignerScreen(runContext));
        
        runContext.ServiceController.Start();

        // Run the App event loop.
        screenApp.Run(mainScreen);
        
        runContext.ServiceController.Stop();
        return Program.ExitSuccess;
    }
}
