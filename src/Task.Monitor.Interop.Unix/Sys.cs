#if __UNIX__
using System.Runtime.InteropServices;

namespace Task.Monitor.Interop.Unix;

// libc calls through the runtime's shim. The flag and name values are the shim's own numbering
// (its PAL_ constants), not libc's.
public sealed class Sys
{
    public const int PAL_O_CLOEXEC  = 0x0010;
    public const int PAL_O_RDONLY   = 0x0000;
    public const int PAL_SC_CLK_TCK = 1;

    [DllImport(Libraries.LibSystemNative, EntryPoint = "SystemNative_Close", SetLastError = true)]
    public static extern int Close(nint fd);

    [DllImport(Libraries.LibSystemNative, EntryPoint = "SystemNative_Open", SetLastError = true)]
    public static extern nint Open(string path, int flags, int mode);

    [DllImport(Libraries.LibSystemNative, EntryPoint = "SystemNative_Read", SetLastError = true)]
    public static extern unsafe int Read(nint fd, byte* buffer, int bufferSize);

    [DllImport(Libraries.LibSystemNative, EntryPoint = "SystemNative_ReadLink", SetLastError = true)]
    public static extern unsafe int ReadLink(string path, byte* buffer, int bufferSize);

    [DllImport(Libraries.LibSystemNative, EntryPoint = "SystemNative_SysConf", SetLastError = true)]
    public static extern long SysConf(int name);
}
#endif
