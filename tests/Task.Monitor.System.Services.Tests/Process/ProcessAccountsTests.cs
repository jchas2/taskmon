using Task.Monitor.System.Services.Process;

namespace Task.Monitor.System.Services.Tests.Process;

public sealed class ProcessAccountsTests
{
    [Theory]
    [InlineData(0u,     ProcessAccount.Root)]
    [InlineData(1u,     ProcessAccount.System)]     // daemon
    [InlineData(33u,    ProcessAccount.System)]     // www-data
    [InlineData(999u,   ProcessAccount.System)]
    [InlineData(65534u, ProcessAccount.System)]     // nobody
    [InlineData(1000u,  ProcessAccount.User)]
    [InlineData(1001u,  ProcessAccount.User)]
    public void FromLinuxUid_Names_The_Account_Kind(uint uid, ProcessAccount expected) =>
        Assert.Equal(expected, ProcessAccounts.FromLinuxUid(uid));

    [Theory]
    [InlineData("S-1-5-18",                                                       ProcessAccount.Root)]
    [InlineData("S-1-5-19",                                                       ProcessAccount.System)]
    [InlineData("S-1-5-20",                                                       ProcessAccount.System)]
    [InlineData("S-1-5-80-956008885-3418522649-1831038044-1853292631-2271478464", ProcessAccount.System)]
    [InlineData("S-1-5-90-0-1",                                                   ProcessAccount.System)]
    [InlineData("S-1-5-96-0-1",                                                   ProcessAccount.System)]
    [InlineData("S-1-5-21-1004336348-1177238915-682003330-1001",                  ProcessAccount.User)]
    [InlineData("S-1-5-180",                                                      ProcessAccount.User)]
    public void FromSid_Names_The_Account_Kind(string sid, ProcessAccount expected) =>
        Assert.Equal(expected, ProcessAccounts.FromSid(sid));

    [Theory]
    [InlineData(0u,          ProcessAccount.Root)]
    [InlineData(1u,          ProcessAccount.System)]
    [InlineData(88u,         ProcessAccount.System)]
    [InlineData(499u,        ProcessAccount.System)]
    [InlineData(4294967294u, ProcessAccount.System)]
    [InlineData(500u,        ProcessAccount.User)]
    [InlineData(501u,        ProcessAccount.User)]
    public void FromUid_Names_The_Account_Kind(uint uid, ProcessAccount expected) =>
        Assert.Equal(expected, ProcessAccounts.FromUid(uid));
}
