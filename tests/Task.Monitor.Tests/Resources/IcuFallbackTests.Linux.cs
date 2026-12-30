#if __LINUX__
using Task.Monitor.Resources;

namespace Task.Monitor.Tests.Resources;

// Fallback mode can't be turned on here as it changes the whole process. CI runs
// eng/tools/check-icu-fallback.sh on the published executable, with ICU removed, to cover it.
public sealed class IcuFallbackTests
{
    [Fact]
    public void Apply_Changes_Nothing_When_Icu_Is_Installed()
    {
        IcuFallback.Apply();

        Assert.False(IcuFallback.IsActive);
        Assert.False(AppContext.TryGetSwitch("System.Globalization.Invariant", out bool invariant) && invariant);
    }

    private static string? SystemLanguage(string? all, string? messages, string? lang) =>
        IcuFallback.SystemLanguage(name => name switch {
            "LC_ALL"      => all,
            "LC_MESSAGES" => messages,
            "LANG"        => lang,
                        _ => null
        });

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(".UTF-8")]
    [InlineData("C")]
    [InlineData("C.UTF-8")]
    [InlineData("POSIX")]
    public void SystemLanguage_Is_Null_For_A_Locale_Without_A_Language(string? locale) =>
        Assert.Null(SystemLanguage(null, null, locale));

    [Theory]
    [InlineData("de_DE.UTF-8",       "de-DE")]
    [InlineData("pt_BR",             "pt-BR")]
    [InlineData("de",                "de")]
    [InlineData("de_DE@euro",        "de-DE")]
    [InlineData("sr_RS.UTF-8@latin", "sr-RS")]
    public void SystemLanguage_Is_The_Culture_Name_Of_The_Locale(string locale, string expected) =>
        Assert.Equal(expected, SystemLanguage(null, null, locale));

    [Theory]
    [InlineData("fr_FR.UTF-8", "it_IT.UTF-8", "de_DE.UTF-8", "fr-FR")]
    [InlineData(null,          "it_IT.UTF-8", "de_DE.UTF-8", "it-IT")]
    [InlineData("",            "",            "de_DE.UTF-8", "de-DE")]
    [InlineData("C",           "it_IT.UTF-8", "de_DE.UTF-8", null)]
    public void SystemLanguage_Takes_The_First_Variable_That_Is_Set(
        string? all,
        string? messages,
        string? lang,
        string? expected) =>
        Assert.Equal(expected, SystemLanguage(all, messages, lang));
}
#endif
