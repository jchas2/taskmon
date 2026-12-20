#if __LINUX__
namespace Task.Monitor.System.Services.Gpu;

public partial class GpuService
{
    // TODO: Linux - adapters from /sys/class/drm/card*/device (vendor, device, driver).
    private void OnStartGpuSpecs(GpuSpecs specs) { }
}
#endif
