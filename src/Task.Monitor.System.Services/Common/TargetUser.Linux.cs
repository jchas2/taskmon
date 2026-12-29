#if __LINUX__
using Task.Monitor.Interop.Unix;
using Task.Monitor.System.Native;

namespace Task.Monitor.System.Services.Common;

// The user Task Monitor acts for: whoever runs it, or under sudo or pkexec the user who ran that,
// so their own services and settings are shown rather than root's.
public sealed class TargetUser
{
    public static TargetUser Current()
    {
        uint euid      = Sys.GetEUid();
        uint targetUid = ResolveUid(
            euid,
            Environment.GetEnvironmentVariable("SUDO_UID"),
            Environment.GetEnvironmentVariable("PKEXEC_UID"));

        return new TargetUser {
            Uid            = targetUid,
            Name           = UserAccounts.GetUserName(targetUid),
            IsRoot         = euid == 0,
            IsSessionOwner = targetUid == euid,
            HomeDirectory  = UserAccounts.GetHomeDirectory(targetUid) ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)
        };
    }

    public string Describe() =>
        $"target user {Name ?? "NOT FOUND"} (uid {Uid}), {(IsRoot ? "running as root" : "not running as root")}, " +
        $"{(IsSessionOwner ? "in the user's session" : "outside the user's session")}";

    public string HomeDirectory { get; private init; } = string.Empty;

    public bool IsRoot { get; private init; }

    // False under sudo or pkexec: Task Monitor runs as root, outside the target user's session.
    public bool IsSessionOwner { get; private init; }

    public string? Name { get; private init; }

    // Root itself, when Task Monitor runs as root without sudo or pkexec.
    public static uint ResolveUid(uint euid, string? sudoUid, string? pkexecUid)
    {
        if (euid != 0) {
            return euid;
        }

        if (uint.TryParse(sudoUid, out uint sudoer) && sudoer != 0) {
            return sudoer;
        }

        return uint.TryParse(pkexecUid, out uint pkexecUser) && pkexecUser != 0 ? pkexecUser : 0;
    }

    public uint Uid { get; private init; }
}
#endif
