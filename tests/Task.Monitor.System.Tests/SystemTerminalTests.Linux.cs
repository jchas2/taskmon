#if __LINUX__
namespace Task.Monitor.System.Tests;

public sealed partial class SystemTerminalTests
{
    [Theory]
    [InlineData("xterm")]
    [InlineData("xterm-256color")]
    public void DrawsBlocksWithGaps_Finds_Xterm_Among_The_Parents(string term)
    {
        Assert.True(SystemTerminal.DrawsBlocksWithGaps(term, () => ["bash", "xterm", "systemd"]));
        Assert.True(SystemTerminal.DrawsBlocksWithGaps(term, () => ["sudo", "sudo", "bash", "xterm", "systemd"]));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("alacritty")]
    [InlineData("foot")]
    [InlineData("rxvt-unicode-256color")]
    [InlineData("screen-256color")]
    [InlineData("sterling")]
    [InlineData("tmux-256color")]
    [InlineData("xterm-ghostty")]
    [InlineData("xterm-kitty")]
    public void DrawsBlocksWithGaps_Is_False_For_Other_Names_Without_Reading_The_Parents(string? term)
    {
        Assert.False(SystemTerminal.DrawsBlocksWithGaps(term, NoAncestorsExpected));
    }

    [Fact]
    public void DrawsBlocksWithGaps_Is_False_For_Ptyxis_Under_Sudo()
    {
        Assert.False(
            SystemTerminal.DrawsBlocksWithGaps("xterm-256color", () => ["sudo", "sudo", "bash", "ptyxis-agent", "ptyxis", "systemd"]));
    }

    [Fact]
    public void DrawsBlocksWithGaps_Is_False_When_The_Parents_Cannot_Be_Read()
    {
        Assert.False(SystemTerminal.DrawsBlocksWithGaps("xterm-256color", () => []));
        Assert.False(SystemTerminal.DrawsBlocksWithGaps("xterm-256color", () => [string.Empty]));
    }

    [Theory]
    [InlineData("linux")]
    [InlineData("st")]
    [InlineData("st-256color")]
    [InlineData("stterm-256color")]
    public void DrawsBlocksWithGaps_Is_True_For_The_Console_And_St_By_Name(string term)
    {
        Assert.True(SystemTerminal.DrawsBlocksWithGaps(term, NoAncestorsExpected));
    }

    [Fact]
    public void EnumerateAncestorNames_Finds_This_Processes_Parent()
    {
        Assert.False(string.IsNullOrEmpty(SystemTerminal.EnumerateAncestorNames().FirstOrDefault()));
    }

    private static IEnumerable<string> NoAncestorsExpected() =>
        throw new InvalidOperationException("TERM was enough, so the parents shouldn't be read");
}
#endif
