#if __LINUX__
namespace Task.Monitor.System.Services.Memory;

public partial class MemoryService
{
    // TODO: Linux - total memory from /proc/meminfo; speed, slots and form factor need SMBIOS
    // (/sys/firmware/dmi/tables), which only root can read.
    private void OnStartMemorySpecs(MemorySpecs specs) { }
}
#endif
