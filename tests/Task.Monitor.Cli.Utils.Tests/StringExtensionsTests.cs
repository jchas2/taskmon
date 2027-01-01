namespace Task.Monitor.Cli.Utils.Tests;

public sealed class StringExtensionsTests
{
    [Theory]
    [InlineData("OK",       6, "  OK  ")]
    [InlineData("OK",       5, " OK  ")]
    [InlineData("Cancel",   3, "Can")]
    [InlineData("公司",     8, "  公司  ")]
    [InlineData("公司名稱", 5, "公司 ")]
    public void CentreWithLength_Fills_The_Width_In_Columns(string text, int width, string expected) =>
        Assert.Equal(expected, text.CentreWithLength(width));

    [Theory]
    [InlineData("Wi-Fi",        8,  "Wi-Fi   ")]
    [InlineData("Ethernet",     5,  "Ether")]
    [InlineData("Ethernet",     0,  "")]
    [InlineData("イーサネット", 14, "イーサネット  ")]
    [InlineData("イーサネット", 10, "イーサネッ")]
    [InlineData("イーサネット", 5,  "イー ")]
    [InlineData("📁📁📁",       5,  "📁📁 ")]
    public void PadOrTruncate_Fills_The_Width_In_Columns(string text, int width, string expected) =>
        Assert.Equal(expected, text.PadOrTruncate(' ', width));

    [Theory]
    [InlineData("📁")]
    [InlineData("🚀")]
    [InlineData("🤖")]
    [InlineData("✅")]
    [InlineData("⭐")]
    public void TerminalWidth_Counts_An_Emoji_As_Two_Columns(string emoji) =>
        Assert.Equal(2, emoji.TerminalWidth());

    [Fact]
    public void TerminalWidth_Counts_CJK_Characters_As_Two_Columns()
    {
         Assert.Equal(8, "公司名稱".TerminalWidth());
    }

    [Theory]
    [InlineData("Cafe\u0301",         4)]
    [InlineData("\u304B\u3099",       2)]
    [InlineData("\u1112\u1161\u11AB", 2)]
    public void TerminalWidth_Counts_Combining_Characters_As_No_Columns(string text, int expected) =>
        Assert.Equal(expected, text.TerminalWidth());

    [Fact]
    public void TerminalWidth_Handles_Mixed_Ascii_And_Wide_Text()
    {
        Assert.Equal(10, "TODO: 公司".TerminalWidth());
    }

    [Fact]
    public void TerminalWidth_Of_Ascii_Equals_Char_Length()
    {
        Assert.Equal(5, "Hello".TerminalWidth());
    }

    [Fact]
    public void TruncateToTerminalWidth_Includes_A_Wide_Char_That_Exactly_Fits()
    {
        int length = "AB公".TruncateToTerminalWidth(4, out int width);

        Assert.Equal(3, length);
        Assert.Equal(4, width);
    }

    [Fact]
    public void TruncateToTerminalWidth_Keeps_Whole_Ascii_Text_That_Fits()
    {
        int length = "Hello".TruncateToTerminalWidth(10, out int width);

        Assert.Equal(5, length);
        Assert.Equal(5, width);
    }

    [Fact]
    public void TruncateToTerminalWidth_Of_Empty_Text_Is_Empty()
    {
        int length = "".TruncateToTerminalWidth(10, out int width);

        Assert.Equal(0, length);
        Assert.Equal(0, width);
    }

    [Fact]
    public void TruncateToTerminalWidth_Stops_Before_A_Wide_Char_That_Would_Overflow()
    {
        int length = "AB公".TruncateToTerminalWidth(3, out int width);

        Assert.Equal(2, length);
        Assert.Equal(2, width);
    }

    [Fact]
    public void TruncateToTerminalWidth_Truncates_Ascii_Text_By_Char_Count()
    {
        int length = "Hello World".TruncateToTerminalWidth(5, out int width);

        Assert.Equal(5, length);
        Assert.Equal(5, width);
    }

    [Fact]
    public void WrapToTerminalWidth_Breaks_At_Spaces() =>
        Assert.Equal(
            ["Temperatures from", "the kernel appear", "here."],
            "Temperatures from the kernel appear here.".WrapToTerminalWidth(17, int.MaxValue));

    [Fact]
    public void WrapToTerminalWidth_Cuts_The_Last_Line_Allowed() =>
        Assert.Equal(["Temperatures", "from the ker"], "Temperatures from the kernel".WrapToTerminalWidth(12, 2));

    [Fact]
    public void WrapToTerminalWidth_Keeps_Text_That_Fits() =>
        Assert.Equal(["No sensors."], "No sensors.".WrapToTerminalWidth(40, 3));
}
