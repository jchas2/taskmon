#if __LINUX__
namespace Task.Monitor.System.Services.Process;

public partial class ProcessService
{
    // TODO: Linux - one process from /proc/<pid>/stat, status and cmdline.
    internal ProcessSample? GetProcessSampleInternal(int pid) => null;
}
#endif
