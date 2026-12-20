namespace Task.Monitor.Interop.Linux;

public static class Libraries
{
    // The .NET runtime's own native shim, which every .NET app carries (built into a NativeAOT
    // binary). Calling libc through it avoids guessing libc's file name, which differs between
    // glibc and musl.
    public const string LibSystemNative = "libSystem.Native";
}
