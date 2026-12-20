#if __LINUX__
using SysDiag = System.Diagnostics;

namespace Task.Monitor.System.Services.Process;

public partial class ProcessService
{
    // TODO: Linux - mapped files from /proc/<pid>/maps.
    internal static bool GetModulesInternal(SysDiag::Process process, out List<ModuleInfo> moduleInfos)
    {
        moduleInfos = [];
        return false;
    }
}
#endif
