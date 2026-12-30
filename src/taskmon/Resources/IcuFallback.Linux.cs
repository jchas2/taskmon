#if __LINUX__
using Task.Monitor.Interop.Linux;

namespace Task.Monitor.Resources;

internal static class IcuFallback
{
    private static readonly string[] localeEnvVars = ["LC_ALL", "LC_MESSAGES", "LANG"];

    internal static void Apply()
    {
        // Call into Microsoft's .net native component to try and load ICU for Unicode / culture / globalisation
        // support on Linux. 
        if (Icu.Load() != 0) {
            return;
        }

        // The runtime ends the process at its first use of a culture when ICU isn't installed. Its invariant
        // mode needs no ICU, but formats every culture as the invariant one.
        AppContext.SetSwitch("System.Globalization.Invariant", true);
        AppContext.SetSwitch("System.Globalization.PredefinedCulturesOnly", false);

        IsActive = true;
    }

    internal static bool IsActive { get; private set; }

    internal static string? SystemLanguage(Func<string, string?> getEnvironmentVariable)
    {
        string? locale = localeEnvVars
            .Select(getEnvironmentVariable)
            .FirstOrDefault(value => !string.IsNullOrEmpty(value));

        // The culture name of a locale such as de_DE.UTF-8 or sr_RS@latin, or null when none is set.
        string? name = locale?.Split('.', '@')[0].Replace('_', '-');

        return name is "" or "C" or "POSIX"
            ? null
            : name;
    }
}
#endif
