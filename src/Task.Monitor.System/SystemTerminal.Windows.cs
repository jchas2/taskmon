using System.Diagnostics;
using System.Runtime.InteropServices;
using Task.Monitor.Interop.Win32;
using Task.Monitor.System.Native;

namespace Task.Monitor.System;

public partial class SystemTerminal
{
#if __WIN32__    
    private bool CursorVisibleInternal
    {
        get {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) {
                return Console.CursorVisible;
            }

            return false;
        }
        set {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows)) {
                Console.CursorVisible = value;
            }
        }
    }

    private static DrawingCapabilities DetectDrawingCapabilitiesInternal() =>
        IsLegacyConsoleHostInternal()
            ? DrawingCapabilities.All & ~DrawingCapabilities.QuadrantGlyphs
            : DrawingCapabilities.All;

    private void EnableAnsiTerminalCodesInternal()
    {
        if (Console.IsOutputRedirected) {
            return;
        }

        // Not all terminals on Windows platforms (conhost.exe as an example) support VT/ANSI escape codes.
        // We attempt to enable here to support older terminals.
        nint consoleHandle = ProcessEnv.GetStdHandle(ProcessEnv.STD_OUTPUT_HANDLE);
        
        if (consoleHandle == 0 || consoleHandle == -1) {
            PInvokeErrorHelpers.AssertOnLastError(nameof(ProcessEnv.GetStdHandle));
            PInvokeErrorHelpers.TraceOnLastError(nameof(ProcessEnv.GetStdHandle));
            return;
        }

        if (!ConsoleApi.GetConsoleMode(consoleHandle, out uint originalMode)) {
            PInvokeErrorHelpers.AssertOnLastError(nameof(ConsoleApi.GetConsoleMode));
            PInvokeErrorHelpers.TraceOnLastError(nameof(ConsoleApi.GetConsoleMode));
            return;
        }

        uint newMode = originalMode |= ConsoleApi.ENABLE_VIRTUAL_TERMINAL_PROCESSING;

        if (!ConsoleApi.SetConsoleMode(consoleHandle, newMode)) {
            PInvokeErrorHelpers.AssertOnLastError(nameof(ConsoleApi.SetConsoleMode));
            PInvokeErrorHelpers.TraceOnLastError(nameof(ConsoleApi.SetConsoleMode));
        }
    }

    private static bool IsLegacyConsoleHostInternal()
    {
        // conhost.exe's WindowClass - it has trouble rendering some glyphs, used for fallback logic.
        const string LegacyConsoleWindowClass = "ConsoleWindowClass";

        nint window = ConsoleApi.GetConsoleWindow();

        return window != 0 &&
               DesktopWindows.GetClassName(window) == LegacyConsoleWindowClass;
    }
#endif
}
