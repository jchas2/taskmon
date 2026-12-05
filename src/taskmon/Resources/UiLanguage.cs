using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Task.Monitor.Resources;

internal static class UiLanguage
{
    internal const string UiLanguageEnvVar = "TASKMON_UI_LANGUAGE";

    private const string English = "en";

    private static readonly CultureInfo SystemUiCulture = CultureInfo.CurrentUICulture;

    private static readonly UiLanguageChoice British = new("en-GB", "English (United Kingdom)");

    internal static readonly IReadOnlyList<UiLanguageChoice> Choices =
    [
        new("da",    "Dansk"),
        new("de",    "Deutsch"),
        British,
        new("en-US", "English (United States)"),
        new("es",    "Español"),
        new("fr",    "Français"),
        new("it",    "Italiano"),
        new("nl",    "Nederlands"),
        new("pl",    "Polski"),
        new("pt-BR", "Português (Brasil)"),
    ];

    public static void Apply(string? configured = null) =>
        SetUiCulture(Resolve(
            Environment.GetEnvironmentVariable,
            configured,
            SystemUiCulture,
            CultureInfo.CurrentCulture) ?? SystemUiCulture);

    internal static void ApplyCommandLine(string code)
    {
        CommandLineLanguage = code;
        SetUiCulture(CultureInfo.GetCultureInfo(code));
    }

    internal static string? CommandLineLanguage { get; private set; }

    internal static UiLanguageChoice? Find(string? configured)
    {
        if (!TryGetCulture(configured, out CultureInfo? culture)) {
            return null;
        }

        for (; !string.IsNullOrEmpty(culture.Name); culture = culture.Parent) {
            string name = culture.Name;

            if (Choices.FirstOrDefault(choice => string.Equals(choice.Code, name, StringComparison.OrdinalIgnoreCase)) is { } found) {
                return found;
            }
        }

        return null;
    }

    private static bool IsEnglish(CultureInfo culture) =>
        string.Equals(culture.TwoLetterISOLanguageName, English, StringComparison.OrdinalIgnoreCase);

    internal static string? OverriddenBy(string? commandLine, Func<string, string?> getEnvironmentVariable)
    {
        if (!string.IsNullOrEmpty(commandLine)) {
            return "--lang";
        }

        return TryGetCulture(getEnvironmentVariable(UiLanguageEnvVar), out _) ? UiLanguageEnvVar : null;
    }

    internal static CultureInfo? Resolve(
        Func<string, string?> getEnvironmentVariable,
        string?               configured,
        CultureInfo           displayCulture,
        CultureInfo           regionCulture)
    {
        if (TryGetCulture(getEnvironmentVariable(UiLanguageEnvVar), out CultureInfo? requested)) {
            return requested;
        }

        if (TryGetCulture(configured, out CultureInfo? chosen)) {
            return chosen;
        }

        if (IsEnglish(displayCulture) &&
            IsEnglish(regionCulture) &&
            !string.Equals(displayCulture.Name, regionCulture.Name, StringComparison.OrdinalIgnoreCase)) {
            return CultureInfo.GetCultureInfo(regionCulture.Name);
        }

        return null;
    }

    private static void SetUiCulture(CultureInfo culture)
    {
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentUICulture              = culture;
    }

    internal static UiLanguageChoice SystemChoice() => SystemChoice(SystemUiCulture, CultureInfo.CurrentCulture);

    internal static UiLanguageChoice SystemChoice(CultureInfo displayCulture, CultureInfo regionCulture)
    {
        CultureInfo culture = Resolve(
            _ => null,
            null,
            displayCulture,
            regionCulture) ?? displayCulture;

        return Find(culture.Name) ?? British;
    }

    private static bool TryGetCulture(string? name, [NotNullWhen(true)] out CultureInfo? culture)
    {
        culture = null;

        if (string.IsNullOrWhiteSpace(name)) {
            return false;
        }

        try {
            culture = CultureInfo.GetCultureInfo(name.Trim());
            return true;
        }
        catch (CultureNotFoundException) {
            return false;
        }
    }
}
