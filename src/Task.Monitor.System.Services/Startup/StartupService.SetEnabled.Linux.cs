#if __LINUX__
using System.Diagnostics;
using Task.Monitor.System.Services.Common;
using Task.Monitor.System.Services.SystemdServices;

namespace Task.Monitor.System.Services.Startup;

public partial class StartupService
{
    private partial StartupToggleResult ApplyEnabled(StartupEntry entry, bool enabled)
    {
        if (entry.Autostart is { } file) {
            return SetAutostartEnabled(file, enabled);
        }

        if (entry.Unit is not { } unit || SystemdServiceLookup.FindSystemctl() is not { } systemctl) {
            return StartupToggleResult.NotSupported;
        }

        TargetUser user = TargetUser.Current();

        return SetUnitEnabled(
            unit,
            enabled,
            user.IsRoot,
            SystemdServiceLookup.ScopeArguments(
                SystemdScope.User,
                user.IsRoot,
                user.IsSessionOwner,
                user.Name),
            arguments => ExternalCommand.Run(systemctl, arguments));
    }

    internal static StartupToggleResult SetAutostartEnabled(AutostartTarget target, bool enabled)
    {
        // Toggles the Hidden field in the user's file or creates one if it doesn't exist.
        // The system file remains unchanged. 
        try {
            string? userText   = File.Exists(target.UserPath) ? File.ReadAllText(target.UserPath) : null;
            string? systemText = target.SystemPath is { } systemPath && File.Exists(systemPath) ? File.ReadAllText(systemPath) : null;

            if (userText is null && systemText is null) {
                return StartupToggleResult.NotFound;
            }

            if (!enabled) {
                WriteUserFile(target.UserPath, userText is null ? XdgAutostart.TurnOffFile : XdgAutostart.WithHidden(userText));
                return StartupToggleResult.Succeeded;
            }

            if (userText is not null) {
                string remaining = XdgAutostart.WithoutTurnOff(userText);

                if (!XdgAutostart.IsEmpty(remaining) && remaining != systemText) {
                    WriteUserFile(target.UserPath, remaining);
                    return StartupToggleResult.Succeeded;
                }

                File.Delete(target.UserPath);
            }

            // With no file of the user's, the system file decides, and its package may ship it off.
            if (systemText is not null && XdgAutostart.IsTurnedOff(systemText)) {
                WriteUserFile(target.UserPath, XdgAutostart.WithoutTurnOff(systemText));
            }

            return StartupToggleResult.Succeeded;
        }
        catch (UnauthorizedAccessException) {
            return StartupToggleResult.AccessDenied;
        }
        catch (IOException ex) {
            Trace.WriteLine($"{nameof(SetAutostartEnabled)} {target.UserPath}: {ex.Message}");
            return StartupToggleResult.Failed;
        }
    }

    internal static StartupToggleResult SetUnitEnabled(
        SystemdUnitTarget                    unit,
        bool                                 enabled,
        bool                                 isRoot,
        string[]                             userArguments,
        Func<IReadOnlyList<string>, string?> systemctl)
    {
        // A unit enabled for every user is turned off in /etc/systemd/user, for all of them, which needs root.
        if (!enabled && unit.ForEveryUser) {
            if (!isRoot) {
                return StartupToggleResult.AccessDenied;
            }

            systemctl(["--global", "disable", unit.Unit]);
        }

        systemctl([.. userArguments, enabled ? "enable" : "disable", unit.Unit]);
        
        string? output = systemctl([.. userArguments, "list-unit-files", "--plain", "--no-legend", "--no-pager", "--full", unit.Unit]);

        if (output is null) {
            return StartupToggleResult.Failed;
        }

        if (SystemdServiceLookup.ParseUnitFiles(output).GetValueOrDefault(unit.Unit) is not { } state) {
            return StartupToggleResult.NotFound;
        }

        if (SystemdStartupUnits.IsEnabled(state) == enabled) {
            return StartupToggleResult.Succeeded;
        }

        Trace.WriteLine($"{nameof(SetUnitEnabled)} {unit.Unit}: still {state}");
        return StartupToggleResult.Failed;
    }

    private static void WriteUserFile(string path, string text)
    {
        List<string> created = [];

        for (string? folder = Path.GetDirectoryName(path); 
             folder is not null && !Directory.Exists(folder); 
             folder = Path.GetDirectoryName(folder)) {
            
            created.Add(folder);
        }

        // Under sudo the files are written as root, so a new file, and any folder made for it, is given
        // to the user. Writing over a file keeps its owner.
        if (created.Count > 0) {
            Directory.CreateDirectory(created[0]);
            created.ForEach(PathPermissions.EnsureUserOwnership);
        }

        bool existed = File.Exists(path);
        File.WriteAllText(path, text);

        if (!existed) {
            PathPermissions.EnsureUserOwnership(path);
        }
    }
}
#endif
