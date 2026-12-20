#if __LINUX__
namespace Task.Monitor.System.Services.Gpu;

public partial class GpuService
{
    // TODO: Linux - memory use from DRM sysfs (mem_info_vram_used on amdgpu) or NVML.
    private void OnDoWorkGpuMemoryMetrics(GpuInfo gpuInfo) { }

    // TODO: Linux - per-process engine time from the drm-engine-* keys in /proc/<pid>/fdinfo.
    private void OnDoWorkGpuPidMetrics(GpuInfo gpuInfo) { }

    private void OnStartGpuPidMetrics() { }

    private void OnStopGpuPidMetrics() { }
}
#endif
