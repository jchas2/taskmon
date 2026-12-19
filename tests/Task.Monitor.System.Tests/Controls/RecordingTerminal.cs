using System.Drawing;
using System.Text;

using Task.Monitor.Cli.Utils;
namespace Task.Monitor.System.Tests.Controls;

public sealed class RecordingTerminal : ISystemTerminal
{
    private readonly StringBuilder output = new();

    private Color backgroundColor = Color.Black;
    private Color foregroundColor = Color.White;

    public Color BackgroundColor
    {
        get => backgroundColor;
        set { backgroundColor = value; BackgroundColorSets++; }
    }

    public int BackgroundColorSets { get; private set; }

    public void Clear() { }

    public int  CursorLeft    { get; set; }
    public int  CursorTop     { get; set; }
    public bool CursorVisible { get; set; }

    public void EnableAnsiTerminalCodes() { }

    public Color ForegroundColor
    {
        get => foregroundColor;
        set { foregroundColor = value; ForegroundColorSets++; }
    }

    public int ForegroundColorSets { get; private set; }

    public bool IsRedirected => false;

    public bool KeyAvailable => false;

    public string Output => output.ToString();

    public ConsoleKeyInfo ReadKey() => default;

    public void Reset()
    {
        output.Clear();
        WriteSpanCalls         = 0;
        WriteCharCalls         = 0;
        WriteStringCalls       = 0;
        SetCursorPositionCalls = 0;
        ForegroundColorSets    = 0;
        BackgroundColorSets    = 0;
    }

    public void SetCursorPosition(int left, int top) => SetCursorPositionCalls++;

    public int SetCursorPositionCalls { get; private set; }

    public TextWriter StdError => TextWriter.Null;
    public TextReader StdIn    => TextReader.Null;
    public TextWriter StdOut   => TextWriter.Null;

    public int WindowHeight => 24;

    public int WindowWidth => 80;

    public void Write(ReadOnlySpan<char> chars)
    {
        WriteSpanCalls++;
        output.Append(chars);
    }

    public void Write(char ch)
    {
        WriteCharCalls++;
        output.Append(ch);
    }

    public void Write(char ch, int count)
    {
        WriteCharCalls++;
        output.Append(new string(ch, count));
    }

    public void Write(string message)
    {
        WriteStringCalls++;
        output.Append(message);
    }

    public int WriteCharCalls { get; private set; }

    public void WriteEmptyLine() { }
    public void WriteEmptyLineTo(int x) { }
    public void WriteLine(char ch) { }
    public void WriteLine(string message) { }

    public int WriteSpanCalls { get; private set; }

    public int WriteStringCalls { get; private set; }
}
