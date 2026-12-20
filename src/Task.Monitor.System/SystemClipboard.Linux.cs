#if __LINUX__
namespace Task.Monitor.System;

public static partial class SystemClipboard
{
    // TODO: Linux - copy through wl-copy (Wayland) or xclip/xsel (X11), or OSC 52 over SSH.
    private static bool SetTextInternal(string text) => false;
}
#endif
