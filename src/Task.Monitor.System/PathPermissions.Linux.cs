#if __LINUX__
namespace Task.Monitor.System;

public static partial class PathPermissions
{
    // TODO: Linux - chown the path to SUDO_UID/SUDO_GID when run under sudo, as macOS does, so the
    // config and log folders stay owned by the user. Needs a libc binding for Linux.
    private static void EnsureUserOwnershipInternal(string path) { }
}
#endif
