#if __LINUX__
using System.Runtime.InteropServices;

namespace Task.Monitor.Interop.Linux;

// NVIDIA Management Library (nvml.h). The NVIDIA driver installs it; nothing links to it, so a machine
// without the driver fails the first call with DllNotFoundException.
public static unsafe class Nvml
{
    // Only the versioned name is installed without the CUDA development package.
    public const string LibNvidiaMl = "libnvidia-ml.so.1";

    public const int Success               = 0;
    public const int ErrorNotFound         = 6;
    public const int ErrorInsufficientSize = 7;

    public const int DeviceNameBufferSize    = 96;      // NVML_DEVICE_NAME_V2_BUFFER_SIZE
    public const int DriverVersionBufferSize = 80;      // NVML_SYSTEM_DRIVER_VERSION_BUFFER_SIZE

    public const int TemperatureGpu               = 0;  // NVML_TEMPERATURE_GPU
    public const int TemperatureThresholdShutdown = 0;  // NVML_TEMPERATURE_THRESHOLD_SHUTDOWN
    public const int TemperatureThresholdSlowdown = 1;  // NVML_TEMPERATURE_THRESHOLD_SLOWDOWN

    [StructLayout(LayoutKind.Sequential)]
    public struct Memory
    {
        public ulong Total;
        public ulong Free;
        public ulong Used;
    }

    // nvmlPciInfo_t: 68 bytes.
    [StructLayout(LayoutKind.Sequential)]
    public struct PciInfo
    {
        public fixed byte BusIdLegacy[16];
        public uint       Domain;
        public uint       Bus;
        public uint       Device;
        public uint       PciDeviceId;
        public uint       PciSubSystemId;
        public fixed byte BusId[32];
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct ProcessUtilizationSample
    {
        public uint  Pid;
        public ulong TimeStamp;
        public uint  SmUtil;
        public uint  MemUtil;
        public uint  EncUtil;
        public uint  DecUtil;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct Utilization
    {
        public uint Gpu;
        public uint Memory;
    }

    [DllImport(LibNvidiaMl, EntryPoint = "nvmlDeviceGetCount_v2")]
    public static extern int nvmlDeviceGetCount_v2(out uint deviceCount);

    [DllImport(LibNvidiaMl, EntryPoint = "nvmlDeviceGetHandleByIndex_v2")]
    public static extern int nvmlDeviceGetHandleByIndex_v2(uint index, out nint device);

    [DllImport(LibNvidiaMl, EntryPoint = "nvmlDeviceGetMemoryInfo")]
    public static extern int nvmlDeviceGetMemoryInfo(nint device, Memory* memory);

    [DllImport(LibNvidiaMl, EntryPoint = "nvmlDeviceGetName")]
    public static extern int nvmlDeviceGetName(nint device, byte* name, uint length);

    [DllImport(LibNvidiaMl, EntryPoint = "nvmlDeviceGetPciInfo_v3")]
    public static extern int nvmlDeviceGetPciInfo_v3(nint device, PciInfo* pci);

    [DllImport(LibNvidiaMl, EntryPoint = "nvmlDeviceGetPowerUsage")]
    public static extern int nvmlDeviceGetPowerUsage(nint device, out uint milliwatts);

    [DllImport(LibNvidiaMl, EntryPoint = "nvmlDeviceGetProcessUtilization")]
    public static extern int nvmlDeviceGetProcessUtilization(
        nint                      device,
        ProcessUtilizationSample* samples,
        uint*                     sampleCount,
        ulong                     lastSeenTimeStamp);

    [DllImport(LibNvidiaMl, EntryPoint = "nvmlDeviceGetTemperature")]
    public static extern int nvmlDeviceGetTemperature(nint device, int sensorType, out uint celsius);

    [DllImport(LibNvidiaMl, EntryPoint = "nvmlDeviceGetTemperatureThreshold")]
    public static extern int nvmlDeviceGetTemperatureThreshold(nint device, int thresholdType, out uint celsius);

    [DllImport(LibNvidiaMl, EntryPoint = "nvmlDeviceGetUtilizationRates")]
    public static extern int nvmlDeviceGetUtilizationRates(nint device, Utilization* utilization);

    [DllImport(LibNvidiaMl, EntryPoint = "nvmlInit_v2")]
    public static extern int nvmlInit_v2();

    [DllImport(LibNvidiaMl, EntryPoint = "nvmlShutdown")]
    public static extern int nvmlShutdown();

    [DllImport(LibNvidiaMl, EntryPoint = "nvmlSystemGetDriverVersion")]
    public static extern int nvmlSystemGetDriverVersion(byte* version, uint length);
}
#endif
