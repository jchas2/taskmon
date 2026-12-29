#if __UNIX__
using System.Runtime.InteropServices;

namespace Task.Monitor.Interop.Unix;

public sealed class Pwd
{
    // The .net native shim def.
    public unsafe struct Passwd
    {
        public byte* Name;
        public byte* Password;
        public uint  UserId;
        public uint  GroupId;
        public byte* UserInfo;
        public byte* HomeDirectory;
        public byte* Shell;
    }

    [DllImport(Libraries.LibSystemNative, EntryPoint = "SystemNative_GetPwUidR", SetLastError = false)]
    public static extern unsafe int GetPwUidR(
        uint       uid,
        out Passwd pwd,
        byte*      buf,
        int        bufLen);
}
#endif
