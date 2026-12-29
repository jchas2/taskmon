#if __LINUX__
namespace Task.Monitor.System.Native;

public static partial class ErrorCodes
{
    // Linux errno values are all small, so a large code has no text to add.
    private static string? DescribeLarge(uint code) => null;
}
#endif
