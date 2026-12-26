#if __LINUX__
using System.Runtime.InteropServices;

namespace Task.Monitor.Interop.Linux;

// C library calls the runtime's libSystem.Native shim has no wrapper for. The runtime finds the
// system's C library by the name "libc", and NativeAOT links it directly.
public static class Libc
{
    // Leaves the owner or group as it is.
    public const uint Unchanged = uint.MaxValue;

    [DllImport("libc", EntryPoint = "chown", SetLastError = true)]
    public static extern int Chown(string path, uint owner, uint group);
}
#endif
