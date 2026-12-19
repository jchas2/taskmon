#if __APPLE__
using Task.Monitor.Interop.Mach;
using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.Tests.Common;

public sealed class TargetUserTests
{
    [Theory]
    [InlineData(null)]
    [InlineData("0")]
    [InlineData("not a uid")]
    public void As_Root_Without_A_Sudoer_It_Is_The_Console_User(string? sudoUid)
    {
        Assert.Equal(502u, TargetUser.ResolveUid(
            euid: 0,
            uid: 0,
            sudoUid,
            consoleUid: 502));
    }

    [Fact]
    public void As_Root_With_Nobody_At_The_Console_It_Is_Root()
    {
        Assert.Equal(0u, TargetUser.ResolveUid(
            euid: 0,
            uid: 0,
            sudoUid: null,
            consoleUid: null));

        Assert.Equal(0u, TargetUser.ResolveUid(
            euid: 0,
            uid: 0,
            sudoUid: null,
            consoleUid: 0));
    }

    [Fact]
    public void A_Normal_User_Is_Always_Themselves()
    {
        Assert.Equal(501u, TargetUser.ResolveUid(
            euid: 501,
            uid: 501,
            sudoUid: "502",
            consoleUid: 503));
    }

    [Fact]
    public void Describe_Gives_The_User_By_Uid()
    {
        TargetUser user = TargetUser.Current();

        Assert.StartsWith($"target user uid {user.Uid}, ", user.Describe());
    }

    [SkippableFact]
    public void The_Current_User_Owns_Their_Session()
    {
        Skip.If(UniStd.geteuid() == 0, "Under sudo the target is the sudoer, not the caller");

        TargetUser user = TargetUser.Current();

        Assert.Equal(UniStd.getuid(), user.Uid);
        Assert.True(user.IsSessionOwner);
        Assert.True(Directory.Exists(user.HomeDirectory));
        Assert.NotNull(user.Uuid);
    }

    [Fact]
    public void Under_Sudo_It_Is_The_User_Who_Ran_Sudo()
    {
        Assert.Equal(501u, TargetUser.ResolveUid(
            euid: 0,
            uid: 0,
            sudoUid: "501",
            consoleUid: 502));
    }
}
#endif
