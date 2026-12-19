using System.Runtime.InteropServices;

namespace Task.Monitor.Interop.Mach;

public sealed class Libc
{
    public const uint  MNT_DONTBROWSE = 0x00100000;
    public const ulong ST_RDONLY      = 0x1;

    [StructLayout(LayoutKind.Sequential)]
    public unsafe struct StatFs
    {
        public       uint  f_bsize;
        public       int   f_iosize;
        public       ulong f_blocks;
        public       ulong f_bfree;
        public       ulong f_bavail;
        public       ulong f_files;
        public       ulong f_ffree;
        public       ulong f_fsid;
        public       uint  f_owner;
        public       uint  f_type;
        public       uint  f_flags;
        public       uint  f_fssubtype;
        public fixed byte  f_fstypename[16];
        public fixed byte  f_mntonname[1024];
        public fixed byte  f_mntfromname[1024];
        public       uint  f_flags_ext;
        public fixed uint  f_reserved[7];
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct StatVfs
    {
        public ulong f_bsize;
        public ulong f_frsize;
        public uint  f_blocks;
        public uint  f_bfree;
        public uint  f_bavail;
        public uint  f_files;
        public uint  f_ffree;
        public uint  f_favail;
        public ulong f_fsid;
        public ulong f_flag;
        public ulong f_namemax;
    }

    [DllImport(Libraries.LibC, SetLastError = true)]
    public static extern int chown(string path, int owner, int group);

    [DllImport(Libraries.LibC, SetLastError = true)]
    public static extern int statfs(string path, out StatFs buffer);

    [DllImport(Libraries.LibC, SetLastError = true)]
    public static extern int statvfs(string path, out StatVfs buffer);
}
