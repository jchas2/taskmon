using System.Runtime.InteropServices;

namespace Task.Monitor.Interop.Win32;

public static class ProfileApi
{
    [DllImport(Libraries.Kernel32, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool QueryPerformanceFrequency(out long lpFrequency);
}
