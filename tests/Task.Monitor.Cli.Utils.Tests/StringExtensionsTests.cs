namespace Task.Monitor.Cli.Utils.Tests;

public sealed class StringExtensionsTests
{
    [Fact]
    public void TerminalWidth_Counts_CJK_Characters_As_Two_Columns()
    {
         Assert.Equal(8, "公司名稱".TerminalWidth());
    }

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
