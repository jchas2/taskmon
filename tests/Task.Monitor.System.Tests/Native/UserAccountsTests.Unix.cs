#if __UNIX__
using Task.Monitor.System.Native;

namespace Task.Monitor.System.Tests.Native;

public sealed class UserAccountsTests
{
    private const uint RootUid = 0;

    // (uid_t)-1 means "no uid" to chown and setreuid, so no account can have it.
    private const uint NoAccountUid = uint.MaxValue;

    [Fact]
    public void GetHomeDirectory_Gives_An_Absolute_Path_For_Root() =>
        Assert.StartsWith("/", UserAccounts.GetHomeDirectory(RootUid));

    [Fact]
    public void GetHomeDirectory_Is_Null_For_A_Uid_With_No_Account() =>
        Assert.Null(UserAccounts.GetHomeDirectory(NoAccountUid));

    [Fact]
    public void GetUserName_Finds_Root() =>
        Assert.Equal("root", UserAccounts.GetUserName(RootUid));

    [Fact]
    public void GetUserName_Is_Null_For_A_Uid_With_No_Account() =>
        Assert.Null(UserAccounts.GetUserName(NoAccountUid));
}
#endif
