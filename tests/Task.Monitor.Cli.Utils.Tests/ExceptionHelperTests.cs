namespace Task.Monitor.Cli.Utils.Tests;

public sealed class ExceptionHelperTests : IDisposable
{
    private const string LeaveAltScreen = "\u001b[?1049l";
    private const string ShowCursor     = "\u001b[?25h";

    private readonly TextWriter   originalOut = Console.Out;
    private readonly StringWriter screen      = new();

    public ExceptionHelperTests()
    {
        // Both streams go to one writer, as they do in a terminal, so their order can be checked.
        Console.SetOut(screen);
        OutputWriter.SetErrorWriter(new OutputWriter(screen));
        ConsoleEx.SetAlternateScreenBuffer();
    }

    private static void Crash() =>
        ExceptionHelper.HandleUnhandledException(
            new UnhandledExceptionEventArgs(new InvalidOperationException("boom"), isTerminating: true));

    public void Dispose()
    {
        ConsoleEx.RestoreScreenBuffer();
        OutputWriter.SetErrorWriter(new OutputWriter(Console.Error));
        Console.SetOut(originalOut);
    }

    [Fact]
    public void HandleUnhandledException_Leaves_The_Alternate_Screen_Before_Writing_The_Error()
    {
        Crash();

        string output = screen.ToString();
        int    left   = output.IndexOf(LeaveAltScreen, StringComparison.Ordinal);

        Assert.NotEqual(-1, left);
        Assert.DoesNotContain("boom", output[..left]);
        Assert.Contains("boom", output[left..]);
    }

    [Fact]
    public void HandleUnhandledException_Shows_The_Cursor_Again()
    {
        Crash();

        Assert.Contains(ShowCursor, screen.ToString());
    }

    [Fact]
    public void HandleUnhandledException_Stops_Further_Drawing()
    {
        Crash();
        Console.Out.Write("late drawing");

        Assert.DoesNotContain("late drawing", screen.ToString());
    }
}
