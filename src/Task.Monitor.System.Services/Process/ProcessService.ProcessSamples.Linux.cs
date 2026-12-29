#if __LINUX__
namespace Task.Monitor.System.Services.Process;

public partial class ProcessService
{
    private readonly ProcessSampleReader sampleReader = new();

    // Called from the UI thread, so it can't share the worker's reader.
    internal ProcessSample? GetProcessSampleInternal(int pid) => new ProcessSampleReader().Read(pid, out _);

    internal static bool IsDaemon(
        int  pid,
        int  parentPid,
        uint uid,
        bool isKernelThread)
    {
        const int  InitPid      = 1;
        const uint FirstUserUid = 1000;

        // init and kernel threads, and what init starts as a system account: services, not things a
        // user ran. A user's own services run under their systemd --user instance, not init.
        return pid == InitPid || 
               isKernelThread || 
               (parentPid == InitPid && uid < FirstUserUid);
    }
}
#endif
