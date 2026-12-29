#if __LINUX__
using System.Diagnostics;
using System.Runtime.InteropServices;
using Task.Monitor.Interop.Linux;
using Task.Monitor.Interop.Unix;
using Task.Monitor.System.Native;

namespace Task.Monitor.System;

public static partial class PathPermissions
{
    private static void EnsureUserOwnershipInternal(string path)
    {
        if (Sys.GetEUid() != 0) {
            return;
        }

        (uint Uid, uint Gid)? owner = ResolveOwner(
            Environment.GetEnvironmentVariable("SUDO_UID"),
            Environment.GetEnvironmentVariable("SUDO_GID"),
            Environment.GetEnvironmentVariable("PKEXEC_UID"),
            UserAccounts.GetGroupId);

        if (owner is not (uint uid, uint gid)) {
            return;
        }

        if (Libc.Chown(path, uid, gid) == 0) {
            Trace.WriteLine($"Gave {path} to uid {uid}, gid {gid}");
        }
        else {
            Trace.WriteLine($"Couldn't give {path} to uid {uid}: {Marshal.GetPInvokeErrorMessage(Marshal.GetLastPInvokeError())}");
        }
    }

    internal static (uint Uid, uint Gid)? ResolveOwner(
        string?           sudoUid,
        string?           sudoGid,
        string?           pkexecUid,
        Func<uint, uint?> groupOf)
    {
        uint user;

        if (uint.TryParse(sudoUid, out uint sudoer) && sudoer != 0) {
            if (uint.TryParse(sudoGid, out uint sudoGroup)) {
                return (sudoer, sudoGroup);
            }

            user = sudoer;
        }
        else if (uint.TryParse(pkexecUid, out uint pkexecUser) && pkexecUser != 0) {
            user = pkexecUser;
        }
        else {
            return null;
        }

        return groupOf(user) is { } group ? (user, group) : null;
    }
}
#endif
