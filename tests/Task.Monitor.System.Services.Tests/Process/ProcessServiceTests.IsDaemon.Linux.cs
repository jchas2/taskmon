#if __LINUX__
using Task.Monitor.System.Services.Process;

namespace Task.Monitor.System.Services.Tests.Process;

public sealed partial class ProcessServiceTests
{
    [Theory]
    [InlineData(400, 1,    1000u)]  // a user's orphan, adopted by init
    [InlineData(401, 1350, 1000u)]  // a user service, under systemd --user
    [InlineData(402, 350,  0u)]     // a root process started from a shell
    [InlineData(403, 350,  1000u)]  // a command started from a shell
    public void IsDaemon_Is_False_For_User_Processes_And_Shell_Children(int pid, int parentPid, uint uid)
    {
        Assert.False(ProcessService.IsDaemon(
            pid,
            parentPid,
            uid,
            isKernelThread: false));
    }

    [Theory]
    [InlineData(1,   0, 0u,   false)]  // init (systemd)
    [InlineData(2,   0, 0u,   true)]   // kthreadd
    [InlineData(80,  2, 0u,   true)]   // a kworker kernel thread
    [InlineData(300, 1, 0u,   false)]  // a root system service
    [InlineData(301, 1, 102u, false)]  // a service run as a system account (systemd-resolve)
    [InlineData(302, 1, 999u, false)]
    public void IsDaemon_Is_True_For_Init_Kernel_Threads_And_System_Services(
        int  pid,
        int  parentPid,
        uint uid,
        bool isKernelThread)
    {
        Assert.True(ProcessService.IsDaemon(
            pid,
            parentPid,
            uid,
            isKernelThread));
    }
}
#endif
