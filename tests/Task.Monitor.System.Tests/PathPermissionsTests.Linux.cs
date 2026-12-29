#if __LINUX__
namespace Task.Monitor.System.Tests;

public sealed class PathPermissionsTests
{
    private static uint? GroupOf(uint uid) => uid == 1001 ? 1500 : null;

    [Theory]
    [InlineData(null, null, null)]
    [InlineData("0", "0", null)]
    [InlineData("not a number", null, null)]
    [InlineData(null, null, "1002")]
    public void ResolveOwner_Is_Null_When_Root_Ran_Task_Monitor_Or_The_User_Has_No_Group(
        string? sudoUid,
        string? sudoGid,
        string? pkexecUid) =>
        Assert.Null(PathPermissions.ResolveOwner(
            sudoUid,
            sudoGid,
            pkexecUid,
            GroupOf));

    [Theory]
    [InlineData("1000", "1000", null, 1000u, 1000u)]
    [InlineData("1001", null, null, 1001u, 1500u)]
    [InlineData(null, null, "1001", 1001u, 1500u)]
    [InlineData("0", "0", "1001", 1001u, 1500u)]
    public void ResolveOwner_Is_The_User_Who_Ran_Sudo_Or_Pkexec(
        string? sudoUid,
        string? sudoGid,
        string? pkexecUid,
        uint    uid,
        uint    gid) =>
        Assert.Equal((uid, gid), PathPermissions.ResolveOwner(
            sudoUid,
            sudoGid,
            pkexecUid,
            GroupOf));
}
#endif
