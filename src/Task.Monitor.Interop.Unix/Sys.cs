#if __UNIX__
using System.Runtime.InteropServices;

namespace Task.Monitor.Interop.Unix;

// The .net native shim def.
public sealed class Sys
{
    public const int PAL_O_CLOEXEC  = 0x0010;
    public const int PAL_O_RDONLY   = 0x0000;
    public const int PAL_SC_CLK_TCK = 1;

    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct DirectoryEntry
    {
        public byte* Name;
        public int   NameLength;
        public int   InodeType;
    }

    [DllImport(Libraries.LibSystemNative, EntryPoint = "SystemNative_Close", SetLastError = true)]
    public static extern int Close(nint fd);

    [DllImport(Libraries.LibSystemNative, EntryPoint = "SystemNative_CloseDir", SetLastError = true)]
    public static extern int CloseDir(nint dir);

    // Frees what the shim allocated, as RealPath's result.
    [DllImport(Libraries.LibSystemNative, EntryPoint = "SystemNative_Free")]
    public static extern unsafe void Free(void* pointer);

    [DllImport(Libraries.LibSystemNative, EntryPoint = "SystemNative_Open", SetLastError = true)]
    public static extern nint Open(string path, int flags, int mode);

    [DllImport(Libraries.LibSystemNative, EntryPoint = "SystemNative_OpenDir", SetLastError = true)]
    public static extern nint OpenDir(string path);

    [DllImport(Libraries.LibSystemNative, EntryPoint = "SystemNative_Read", SetLastError = true)]
    public static extern unsafe int Read(nint fd, byte* buffer, int bufferSize);

    [DllImport(Libraries.LibSystemNative, EntryPoint = "SystemNative_ReadDir")]
    public static extern unsafe int ReadDir(nint dir, DirectoryEntry* entry);

    [DllImport(Libraries.LibSystemNative, EntryPoint = "SystemNative_ReadLink", SetLastError = true)]
    public static extern unsafe int ReadLink(string path, byte* buffer, int bufferSize);

    // realpath(3): the path with every link in it resolved, folders included, or null. Free it.
    [DllImport(Libraries.LibSystemNative, EntryPoint = "SystemNative_RealPath", SetLastError = true)]
    public static extern unsafe byte* RealPath(string path);

    [DllImport(Libraries.LibSystemNative, EntryPoint = "SystemNative_SysConf", SetLastError = true)]
    public static extern long SysConf(int name);
}
#endif
