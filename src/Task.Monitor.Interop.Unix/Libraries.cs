#if __UNIX__
namespace Task.Monitor.Interop.Unix;

public static class Libraries
{
    // The .NET runtime's own native shim, which every .NET app carries (built into a NativeAOT
    // binary). Calling libc through it avoids guessing libc's file name, which differs between
    // glibc, musl and macOS.
    public const string LibSystemNative = "libSystem.Native";
}
#endif
