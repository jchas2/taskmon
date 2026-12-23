#if __APPLE__
using System.Runtime.InteropServices;
using Task.Monitor.Interop.Mach;
using Task.Monitor.Interop.Unix;
using Task.Monitor.System.Native;

namespace Task.Monitor.System.Services.Common;

public sealed class TargetUser
{
    private const int PasswdBufferSize = 1024;

    public static TargetUser Current()
    {
        uint euid = UniStd.geteuid();
        uint uid  = UniStd.getuid();

        uint targetUid = ResolveUid(
            euid,
            uid,
            Environment.GetEnvironmentVariable("SUDO_UID"),
            euid == 0 ? UserAccounts.GetConsoleUserId() : null);

        return new TargetUser {
            Uid            = targetUid,
            IsRoot         = euid == 0,
            IsSessionOwner = targetUid == uid,
            HomeDirectory  = GetHomeDirectory(targetUid) ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Uuid           = UserAccounts.GetUserUuid(targetUid)
        };
    }

    public string Describe() =>
        $"target user uid {Uid}, {(IsRoot ? "running as root" : "not running as root")}, " +
        $"{(IsSessionOwner ? "in the user's session" : "outside the user's session")}" +
        $"{(Uuid is null ? ", user UUID NOT FOUND" : string.Empty)}";

    private static unsafe string? GetHomeDirectory(uint uid)
    {
        byte* buffer = stackalloc byte[PasswdBufferSize];

        if (Pwd.GetPwUidR(
            uid, 
            out Pwd.Passwd passwd, 
            buffer, 
            PasswdBufferSize) != 0 || passwd.HomeDirectory == null) {
            
            return null;
        }

        string? home = Marshal.PtrToStringUTF8((IntPtr)passwd.HomeDirectory);
        
        return string.IsNullOrEmpty(home) 
            ? null 
            : home;
    }

    public string  HomeDirectory  { get; private init; } = string.Empty;

    public bool IsRoot { get; private init; }

    public bool IsSessionOwner { get; private init; }

    public static uint ResolveUid(
        uint    euid, 
        uint    uid, 
        string? sudoUid, 
        uint?   consoleUid)
    {
        if (euid != 0) {
            return uid;
        }

        if (uint.TryParse(sudoUid, out uint sudoer) && sudoer != 0) {
            return sudoer;
        }

        return consoleUid is > 0 ? consoleUid.Value : uid;
    }

    public uint Uid { get; private init; }

    public string? Uuid { get; private init; }
}
#endif
