#if __LINUX__
namespace Task.Monitor.System.Services.Gpu;

public partial class GpuService
{
    private List<LinuxAdapter> adapters = [];

    internal GpuDeviceWatch DeviceWatch { get; init; } = new();

    private sealed class LinuxAdapter(GpuDevice device, string name)
    {
        public GpuDevice Device { get; } = device;
        public string    Name   { get; } = name;

        // amdgpu's own counters, which cover every process, not only those this user can read.
        public string? BusyPercentPath { get; init; }
        public string? GttUsedPath     { get; init; }
        public string? VramUsedPath    { get; init; }

        // NVML's handle for an NVIDIA GPU, and the time of the newest process sample it gave.
        public nint  NvmlHandle   { get; init; }
        public ulong NvmlLastSeen { get; set; }
    }
}
#endif
