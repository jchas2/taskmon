using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace Task.Monitor.Resources;

internal static class UiLanguage
{
    internal const string UiLanguageEnvVar = "TASKMON_UI_LANGUAGE";

    private const string English = "en";

    private static readonly CultureInfo systemUiCulture = GetSystemUiCulture();

    private static readonly UiLanguageChoice british = new("en-GB", "English (United Kingdom)");

    internal static readonly IReadOnlyList<UiLanguageChoice> Choices =
    [
        new("da",    "Dansk"),
        new("de",    "Deutsch"),
        british,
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
            systemUiCulture,
            CultureInfo.CurrentCulture) ?? systemUiCulture);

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

        // Shortens the name rather than using culture.Parent, which IcuFallback leaves empty.
        for (string name = culture.Name; name.Length > 0; name = ParentName(name)) {
            if (Choices.FirstOrDefault(choice => string.Equals(choice.Code, name, StringComparison.OrdinalIgnoreCase)) is { } found) {
                return found;
            }
        }

        return null;
    }

    private static CultureInfo GetSystemUiCulture()
    {
#if __LINUX__
        if (IcuFallback.IsActive) {
            return TryGetCulture(IcuFallback.SystemLanguage(Environment.GetEnvironmentVariable), out CultureInfo? culture)
                ? culture
                : CultureInfo.InvariantCulture;
        }
#endif
        return CultureInfo.CurrentUICulture;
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

    private static string ParentName(string name) => name[..Math.Max(0, name.LastIndexOf('-'))];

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
#if __LINUX__
        // Without parent cultures, de-DE doesn't fall back to the de translation by itself.
        if (IcuFallback.IsActive && Find(culture.Name) is { } choice) {
            culture = CultureInfo.GetCultureInfo(choice.Code);
        }
#endif
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        CultureInfo.CurrentUICulture              = culture;
    }

    internal static UiLanguageChoice SystemChoice() => SystemChoice(systemUiCulture, CultureInfo.CurrentCulture);

    internal static UiLanguageChoice SystemChoice(CultureInfo displayCulture, CultureInfo regionCulture)
    {
        CultureInfo culture = Resolve(
            _ => null,
            null,
            displayCulture,
            regionCulture) ?? displayCulture;

        return Find(culture.Name) ?? british;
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
