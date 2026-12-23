#if __UNIX__
using System.Runtime.InteropServices;
using Task.Monitor.Interop.Unix;

namespace Task.Monitor.System.Native;

public static partial class UserAccounts
{
    // Room for the strings the passwd lookup copies out: name, password, full name, home and shell.
    private const int PasswdBufferSize = 1024;

    public static unsafe string? GetHomeDirectory(uint uid)
    {
        byte* buffer = stackalloc byte[PasswdBufferSize];

        int error = Pwd.GetPwUidR(
            uid,
            out Pwd.Passwd passwd,
            buffer,
            PasswdBufferSize);

        return error == 0
            ? ReadField(passwd.HomeDirectory)
            : null;
    }

    public static unsafe string? GetUserName(uint uid)
    {
        byte* buffer = stackalloc byte[PasswdBufferSize];

        int error = Pwd.GetPwUidR(
            uid,
            out Pwd.Passwd passwd,
            buffer,
            PasswdBufferSize);

        return error == 0
            ? ReadField(passwd.Name)
            : null;
    }

    private static unsafe string? ReadField(byte* field)
    {
        string? value = field == null
            ? null
            : Marshal.PtrToStringUTF8((nint)field);

        return string.IsNullOrEmpty(value)
            ? null
            : value;
    }
}
#endif
