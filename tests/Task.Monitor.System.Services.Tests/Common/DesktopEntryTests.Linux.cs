#if __LINUX__
using System.Globalization;
using System.Runtime.Versioning;
using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.Tests.Common;

[SupportedOSPlatform("linux")]
public sealed class DesktopEntryTests : IDisposable
{
    private const string Firefox =
        "# A comment\n" +
        "[Desktop Entry]\n" +
        "Version=1.0\n" +
        "Type=Application\n" +
        "Name=Firefox\n" +
        "Name[de]=Firefox-Browser\n" +
        "Name[pt_BR]=Navegador Firefox\n" +
        "Comment = Browse the web \n" +
        "Exec=env BAMF_DESKTOP_FILE_HINT=/var/lib/snapd/desktop/applications/firefox_firefox.desktop /snap/bin/firefox %u\n" +
        "NoDisplay=false\n" +
        "Name=Second Name\n" +
        "\n" +
        "[Desktop Action new-window]\n" +
        "Name=New Window\n" +
        "Exec=/snap/bin/firefox --new-window %u\n";

    private readonly string folder = Directory.CreateTempSubdirectory("taskmon-desktop-").FullName;

    public void Dispose() => Directory.Delete(folder, recursive: true);

    [Fact]
    public void GetBoolean_Is_False_For_A_Missing_Key() =>
        Assert.False(Parse("[Desktop Entry]\n").GetBoolean("Hidden"));

    [Theory]
    [InlineData("true", true)]
    [InlineData("1", true)]
    [InlineData("false", false)]
    [InlineData("0", false)]
    [InlineData("yes", false)]
    public void GetBoolean_Takes_True_Or_1(string value, bool expected) =>
        Assert.Equal(expected, Parse($"[Desktop Entry]\nNoDisplay={value}\n").GetBoolean("NoDisplay"));

    [Fact]
    public void GetLocalized_Tries_The_Most_Specific_Locale_First()
    {
        DesktopEntry entry = Parse(Firefox);

        Assert.Equal("Navegador Firefox", entry.GetLocalized("Name", ["pt_BR", "pt"]));
        Assert.Equal("Firefox-Browser", entry.GetLocalized("Name", ["de_AT", "de"]));
        Assert.Equal("Firefox", entry.GetLocalized("Name", ["fr"]));
        Assert.Equal("Firefox", entry.GetLocalized("Name", []));
        Assert.Null(entry.GetLocalized("GenericName", ["de"]));
    }

    [Theory]
    [InlineData("pt-BR", new[] { "pt_BR", "pt" })]
    [InlineData("de", new[] { "de" })]
    [InlineData("en-US", new[] { "en_US", "en" })]
    [InlineData("", new string[0])]
    public void LocalesOf_Lists_Language_And_Country_Then_Language(string culture, string[] expected) =>
        Assert.Equal(expected, DesktopEntry.LocalesOf(CultureInfo.GetCultureInfo(culture)));

    private string MakeProgram(string name, bool executable)
    {
        string path = Path.Combine(folder, name);
        File.WriteAllText(path, "#!/bin/sh\n");

        File.SetUnixFileMode(path, executable
            ? UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
            : UnixFileMode.UserRead | UnixFileMode.UserWrite);

        return path;
    }

    private static DesktopEntry Parse(string text) =>
        DesktopEntry.Parse("test.desktop", "/usr/share/applications/test.desktop", text)!;

    [Fact]
    public void Parse_Reads_Only_The_Desktop_Entry_Group()
    {
        DesktopEntry entry = Parse(Firefox);

        Assert.Equal(("test.desktop", "/usr/share/applications/test.desktop"), (entry.Id, entry.Path));
        Assert.Equal("Application", entry.Get("Type"));

        // An action's Name and Exec belong to the action, and a repeated key keeps its first value.
        Assert.Equal("Firefox", entry.Get("Name"));
        Assert.StartsWith("env BAMF_DESKTOP_FILE_HINT=", entry.Get("Exec"));
        Assert.Equal("Browse the web", entry.Get("Comment"));
    }

    [Fact]
    public void Parse_Returns_Null_Without_A_Desktop_Entry_Group()
    {
        Assert.Null(DesktopEntry.Parse("a.desktop", "/a.desktop", "[Desktop Action x]\nName=X\n"));
        Assert.Null(DesktopEntry.Parse("a.desktop", "/a.desktop", "Name=X\n"));
    }

    [Fact]
    public void Parse_Unescapes_Values()
    {
        DesktopEntry entry = Parse("[Desktop Entry]\r\nName=Two\\sWords\\tTab\\nLine\\\\Slash\\;Semicolon\r\n");

        Assert.Equal("Two Words\tTab\nLine\\Slash\\;Semicolon", entry.Get("Name"));
    }

    [Theory]
    [InlineData("/usr/bin/gnome-calculator", "/usr/bin/gnome-calculator")]
    [InlineData("libreoffice --calc %U", "libreoffice")]
    [InlineData("\"/home/alice/.local/bin/claude\" --handle-uri %u", "/home/alice/.local/bin/claude")]
    [InlineData("\"/opt/My Apps/run \\\"it\\\"\" %f", "/opt/My Apps/run \"it\"")]
    [InlineData("env BAMF_DESKTOP_FILE_HINT=/x.desktop GDK_BACKEND=x11 /snap/bin/firefox %u", "/snap/bin/firefox")]
    [InlineData("  ", null)]
    [InlineData(null, null)]
    public void ProgramOf_Takes_The_First_Word_After_Env(string? exec, string? expected) =>
        Assert.Equal(expected, DesktopEntry.ProgramOf(exec));

    [Fact]
    public void ResolveProgram_Finds_An_Executable_On_The_Search_Path()
    {
        string program = MakeProgram("taskmon-test-program", executable: true);

        Assert.Equal(program, DesktopEntry.ResolveProgram("taskmon-test-program", "relative/folder:" + folder));
        Assert.Equal(program, DesktopEntry.ResolveProgram(program, null));
    }

    [Fact]
    public void ResolveProgram_Is_Null_For_A_Missing_Or_Non_Executable_Program()
    {
        string notExecutable = MakeProgram("taskmon-test-data", executable: false);

        Assert.Null(DesktopEntry.ResolveProgram(notExecutable, null));
        Assert.Null(DesktopEntry.ResolveProgram("taskmon-test-data", folder));
        Assert.Null(DesktopEntry.ResolveProgram("taskmon-no-such-program", folder));
        Assert.Null(DesktopEntry.ResolveProgram("bin/relative", folder));
        Assert.Null(DesktopEntry.ResolveProgram(null, folder));
    }
}
#endif
