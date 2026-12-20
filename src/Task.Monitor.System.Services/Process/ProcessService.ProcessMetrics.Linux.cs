#if __LINUX__
namespace Task.Monitor.System.Services.Process;

public partial class ProcessService
{
    // TODO: Linux - enumerate /proc/<pid> for CPU time, memory, threads, user and command line.
    private void OnDoWorkProcessMetrics(ProcessMetrics metrics, ProcessSpecs specs) { }
}
#endif
