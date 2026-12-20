#if __LINUX__
namespace Task.Monitor.System;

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

    // TODO: Linux - detect terminals that draw block glyphs with seams (e.g. the Linux console).
    private static DrawingCapabilities DetectDrawingCapabilitiesInternal() => DrawingCapabilities.All;

    private void EnableAnsiTerminalCodesInternal() { }

    private static bool IsLegacyConsoleHostInternal() => false;
}
#endif
