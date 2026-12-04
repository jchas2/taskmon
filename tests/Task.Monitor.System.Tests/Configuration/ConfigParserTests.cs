using System.Drawing;
using Task.Monitor.Cli.Utils;
using Task.Monitor.Internal.Abstractions;
using Task.Monitor.System.Configuration;
namespace Task.Monitor.System.Tests.Configuration;

public sealed class ConfigParserTests
{
    internal static string MinConfigFileWithAllDataTypes = @"
[data-types]
string-key=string value
bool-true=true
bool-false=false
int-key1=12345678
int-key2=-12345678
console-color-black=black
console-color-darkblue=darkblue
console-color-darkgreen=darkgreen
console-color-darkcyan=darkcyan
console-color-darkred=darkred
console-color-darkmagenta=darkmagenta
console-color-darkyellow=darkyellow
console-color-gray=gray
console-color-darkgray=darkgray
console-color-blue=blue
console-color-green=green
console-color-cyan=cyan
console-color-red=red
console-color-magenta=magenta
console-color-yellow=yellow
console-color-white=white
";

    internal static string ConfigFileWithDottedKeys => @"
[dotted-keys]
control.background=#000000
control.background.highlight.focused=#00FFFF
performance.panel.titlebar.background=#000080
process.list.user.currentnonroot=#00FF00";

    [Fact]
    public void Empty_Config_File_Should_Load_Empty_Config()
    {
        ConfigParser configParser = new("");
        configParser.Parse();

        Assert.NotNull(configParser.Sections);
        Assert.Empty(configParser.Sections);
    }
    
    [Fact]
    public void Empty_Section_Name_Should_Throw_ConfigParsingException()
    {
        ConfigParser configParser = new("[]\nkey1=value1\n");
        
        Assert.Throws<ConfigParseException>(() => configParser.Parse());
    }

    [Theory]
    [InlineData("[ux]\nshow-tips\n", "Line 2:")]
    [InlineData("[ux]\r\nshow-tips\r\n", "Line 2:")]
    [InlineData("[ux]\na=1\n\n1b=2\n", "Line 4:")]
    [InlineData("key=1\n[ux]\n", "Line 1:")]
    [InlineData("[ux]\na=1\n[UX]\nb=2\n", "Line 3:")]
    public void Errors_Name_The_Line(string text, string expected)
    {
        ConfigParser configParser = new(text);

        ConfigParseException ex = Assert.Throws<ConfigParseException>(() => configParser.Parse());

        Assert.StartsWith(expected, ex.Message);
    }

    [Fact]
    public void Hash_Comments_Do_Not_Stop_The_Parse()
    {
        ConfigParser configParser = new("[ux]\na=1\n# a note\nb=2\n[stats]\nc=3\n");
        configParser.Parse();

        Assert.Equal(2, configParser.Sections.Count);
        Assert.Equal("2", configParser.Sections[0].GetString("b"));
        Assert.Equal("3", configParser.Sections[1].GetString("c"));
    }

    [Fact]
    public void Hash_Inside_A_Value_Is_Kept()
    {
        ConfigParser configParser = new("[theme]\nbackground=#000080\n");
        configParser.Parse();

        Assert.Equal("#000080", configParser.Sections[0].GetString("background"));
    }

    [Fact]
    public void Invalid_Config_File_Name_Should_Throw_FileNotFoundException()
    {
        Assert.Throws<FileNotFoundException>(() =>
            new ConfigParser(
                new FileSystem(),
                "_file_does_not_exist.tmp"));
    }

    internal static string MinConfigFile => @"
[section1]
key1=value1
key2=value2";

    [Fact]
    public void Should_Parse_Keys_Containing_Dots()
    {
        var configParser = new ConfigParser(ConfigFileWithDottedKeys);
        configParser.Parse();

        Assert.True(configParser.Sections.Count == 1);
        Assert.Equal("#000000", configParser.Sections[0].GetString("control.background"));
        Assert.Equal("#00FFFF", configParser.Sections[0].GetString("control.background.highlight.focused"));
        Assert.Equal("#000080", configParser.Sections[0].GetString("performance.panel.titlebar.background"));
        Assert.Equal("#00FF00", configParser.Sections[0].GetString("process.list.user.currentnonroot"));
    }

    [Fact]
    public void Should_Parse_Min_Config_File()
    {
        var configParser = new ConfigParser(MinConfigFile);
        configParser.Parse();
        
        Assert.True(configParser.Sections.Count == 1);
        Assert.Equal("section1", configParser.Sections[0].Name);
        Assert.True(configParser.Sections[0].Contains("key1"));
        Assert.Equal("value1", configParser.Sections[0].GetString("key1"));
        Assert.Equal("value2", configParser.Sections[0].GetString("key2"));
    }

    [Fact]
    public void Should_Parse_Min_Config_File_With_All_DataTypes()
    {
        var configParser = new ConfigParser(MinConfigFileWithAllDataTypes);
        configParser.Parse();
        
        Assert.True(configParser.Sections.Count == 1);
        Assert.Equal("data-types", configParser.Sections[0].Name);
        Assert.Equal("string value", configParser.Sections[0].GetString("string-key"));
        Assert.True(configParser.Sections[0].GetBool("bool-true"));
        Assert.False(configParser.Sections[0].GetBool("bool-false"));
        Assert.Equal(12345678, configParser.Sections[0].GetInt("int-key1"));
        Assert.Equal(-12345678, configParser.Sections[0].GetInt("int-key2"));
        // Legacy colour names still parse, via the name-fallback in ConsolePalette.FromHex.
        Assert.Equal(ConsolePalette.Black.ToArgb(),       configParser.Sections[0].GetColour("console-color-black").ToArgb());
        Assert.Equal(ConsolePalette.DarkBlue.ToArgb(),    configParser.Sections[0].GetColour("console-color-darkblue").ToArgb());
        Assert.Equal(ConsolePalette.DarkGreen.ToArgb(),   configParser.Sections[0].GetColour("console-color-darkgreen").ToArgb());
        Assert.Equal(ConsolePalette.DarkCyan.ToArgb(),    configParser.Sections[0].GetColour("console-color-darkcyan").ToArgb());
        Assert.Equal(ConsolePalette.DarkRed.ToArgb(),     configParser.Sections[0].GetColour("console-color-darkred").ToArgb());
        Assert.Equal(ConsolePalette.DarkMagenta.ToArgb(), configParser.Sections[0].GetColour("console-color-darkmagenta").ToArgb());
        Assert.Equal(ConsolePalette.DarkYellow.ToArgb(),  configParser.Sections[0].GetColour("console-color-darkyellow").ToArgb());
        Assert.Equal(ConsolePalette.Gray.ToArgb(),        configParser.Sections[0].GetColour("console-color-gray").ToArgb());
        Assert.Equal(ConsolePalette.DarkGray.ToArgb(),    configParser.Sections[0].GetColour("console-color-darkgray").ToArgb());
        Assert.Equal(ConsolePalette.Blue.ToArgb(),        configParser.Sections[0].GetColour("console-color-blue").ToArgb());
        Assert.Equal(ConsolePalette.Green.ToArgb(),       configParser.Sections[0].GetColour("console-color-green").ToArgb());
        Assert.Equal(ConsolePalette.Cyan.ToArgb(),        configParser.Sections[0].GetColour("console-color-cyan").ToArgb());
        Assert.Equal(ConsolePalette.Red.ToArgb(),         configParser.Sections[0].GetColour("console-color-red").ToArgb());
        Assert.Equal(ConsolePalette.Magenta.ToArgb(),     configParser.Sections[0].GetColour("console-color-magenta").ToArgb());
        Assert.Equal(ConsolePalette.Yellow.ToArgb(),      configParser.Sections[0].GetColour("console-color-yellow").ToArgb());
        Assert.Equal(ConsolePalette.White.ToArgb(),       configParser.Sections[0].GetColour("console-color-white").ToArgb());
    }

    [Theory]
    [InlineData("[ux]\ndefault-theme=Nord ; favourite\n")]
    [InlineData("[ux]\ndefault-theme = Nord\n")]
    [InlineData("[ux]\ndefault-theme=  Nord  \r\n")]
    public void Values_Are_Trimmed(string text)
    {
        ConfigParser configParser = new(text);
        configParser.Parse();

        Assert.Equal("Nord", configParser.Sections[0].GetString("default-theme"));
    }
}
