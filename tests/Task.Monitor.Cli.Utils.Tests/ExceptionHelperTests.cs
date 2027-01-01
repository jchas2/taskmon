using Task.Monitor.Tests.Common;

namespace Task.Monitor.Cli.Utils.Tests;

public sealed class ExceptionHelperTests : IDisposable
{
    private const string LeaveAltScreen = "\u001b[?1049l";
    private const string ShowCursor     = "\u001b[?25h";

    private readonly Exception nested = new InvalidOperationException(
        "outer",
        new IOException("middle", new TimeoutException("root cause")));

    private readonly TextWriter   originalOut = Console.Out;
    private readonly StringWriter screen      = new();

    public ExceptionHelperTests()
    {
        // Both streams go to one writer, as they do in a terminal, so their order can be checked.
        Console.SetOut(screen);
        OutputWriter.SetErrorWriter(new OutputWriter(screen));
        ConsoleEx.SetAlternateScreenBuffer();
    }

    private void AssertWrittenInRed(params string[] expected)
    {
        string[] red = screen.ToString()
            .Split(Environment.NewLine)
            .Where(line => expected.Any(text => line == text.ToRed()))
            .ToArray();

        Assert.Equal(expected.Select(text => text.ToRed()), red);
    }

    private static void Crash() => Crash(new InvalidOperationException("boom"));

    private static void Crash(Exception ex) =>
        ExceptionHelper.HandleUnhandledException(new UnhandledExceptionEventArgs(ex, isTerminating: true));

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

    [Fact]
    public void HandleUnhandledException_Writes_Every_Failure_In_An_Aggregate()
    {
        Crash(new AggregateException(
            Thrown(new InvalidOperationException("first", new IOException("first cause"))),
            new AggregateException(Thrown(new TimeoutException("second")))));

        AssertWrittenInRed("first", "first cause", "second");
    }

    [Fact]
    public void HandleUnhandledException_Writes_The_Inner_Exceptions()
    {
        Crash(Thrown(nested));

        AssertWrittenInRed(
            "System.InvalidOperationException",
            "outer",
            "System.IO.IOException",
            "middle",
            "System.TimeoutException",
            "root cause");

        // The full text of an exception would repeat the lines above.
        Assert.DoesNotContain("System.TimeoutException: root cause", screen.ToString());
    }

    [Fact]
    public void LogException_Names_Each_Inner_Exception()
    {
        using TraceCapture capture = new();

        ExceptionHelper.LogException(nested);

        Assert.Single(capture.LinesContaining("--- EXCEPTION [System.InvalidOperationException]"));
        Assert.Single(capture.LinesContaining("--- INNER EXCEPTION [System.IO.IOException]"));
        Assert.Single(capture.LinesContaining("--- INNER EXCEPTION [System.TimeoutException]"));
    }

    private static Exception Thrown(Exception ex)
    {
        try {
            throw ex;
        }
        catch (Exception thrown) {
            return thrown;
        }
    }
}
