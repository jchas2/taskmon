#if __LINUX__
namespace Task.Monitor.System;

public partial class SystemTerminal
{
    // TODO: Linux - detect terminals that draw block glyphs with seams (e.g. the Linux console).
    private static DrawingCapabilities DetectDrawingCapabilitiesInternal() => DrawingCapabilities.All;
}
#endif
