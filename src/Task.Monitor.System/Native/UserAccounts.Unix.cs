#if __UNIX__
using System.Runtime.InteropServices;
using Task.Monitor.Interop.Unix;

namespace Task.Monitor.System.Native;

public static partial class UserAccounts
{
    // Room for the strings the passwd lookup copies out: name, password, full name, home and shell.
    private const int PasswdBufferSize = 1024;

    // The account's home directory, or null when the uid has no account or the account has no home.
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

    // The account's name, or null when the uid has no account. Each caller picks its own fallback.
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

    // The passwd strings point into the caller's buffer, so they are copied out before it goes.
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
