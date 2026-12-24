#if __LINUX__
using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.DiskSpace;

public static partial class ScanRootProvider
{
    // File systems with no block device that still hold files worth scanning: ZFS datasets, and
    // shares from another machine, or from the host of a VM or of WSL.
    private static readonly HashSet<string> SharedFileSystems = new(StringComparer.Ordinal) {
        "9p",
        "cifs",
        "fuse.sshfs",
        "nfs",
        "nfs4",
        "smb3",
        "smbfs",
        "virtiofs",
        "zfs"
    };

    internal static bool IsHidden(string rootPath) => IsHidden(MountInfo.Read(), rootPath);

    internal static bool IsHidden(IReadOnlyList<MountEntry> mounts, string rootPath) =>
        MountInfo.Find(mounts, rootPath) is { } mount &&
        !MountInfo.IsDiskSource(mount.Source) &&
        !SharedFileSystems.Contains(mount.FileSystem);
}
#endif
