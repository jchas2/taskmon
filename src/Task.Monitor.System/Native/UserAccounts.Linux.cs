#if __LINUX__
using Task.Monitor.Interop.Unix;

namespace Task.Monitor.System.Native;

public static partial class UserAccounts
{
    public static unsafe uint? GetGroupId(uint uid)
    {
        byte* buffer = stackalloc byte[PasswdBufferSize];

        // The user's primary group, from the passwd entry.
        int error = Pwd.GetPwUidR(
            uid,
            out Pwd.Passwd passwd,
            buffer,
            PasswdBufferSize);

        return error == 0
            ? passwd.GroupId
            : null;
    }
}
#endif
