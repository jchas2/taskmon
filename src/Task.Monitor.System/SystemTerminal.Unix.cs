#if __UNIX__
namespace Task.Monitor.System;

// macOS and Linux terminals take ANSI codes without being switched on, and have no legacy console host.
public partial class SystemTerminal
{
    private const string AnsiHideCursor = "\x1b[?25l";
    private const string AnsiShowCursor = "\x1b[?25h";

    private bool cursorVisible;

    private bool CursorVisibleInternal
    {
        get => cursorVisible;
        set {
            cursorVisible = value;
            Console.Out.Write(cursorVisible ? AnsiShowCursor : AnsiHideCursor);
        }
    }

    private void EnableAnsiTerminalCodesInternal() { }

    private static bool IsLegacyConsoleHostInternal() => false;
}
#endif
