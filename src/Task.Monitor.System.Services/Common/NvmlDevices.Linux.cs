#if __LINUX__
using Task.Monitor.System.Native;

namespace Task.Monitor.System.Services.Common;

internal static class NvmlDevices
{
    // NVML's GPUs by the AdapterLuid GpuService gives each from its PCI address, once NVML is
    // initialised. Count is how many NVML lists, on PCI or not.
    internal static Dictionary<long, nint> ByLuid(out int count)
    {
        Dictionary<long, nint> handles = new();

        foreach ((PciAddress address, nint handle) in List(out count)) {
            handles[address.ToLuid()] = handle;
        }

        return handles;
    }

    internal static List<(PciAddress Address, nint Handle)> List(out int count)
    {
        List<(PciAddress Address, nint Handle)> devices = [];

        count = NvmlLibrary.DeviceCount();

        for (int i = 0; i < count; i++) {
            if (NvmlLibrary.TryGetHandle(i, out nint handle) &&
                NvmlLibrary.TryGetBusId(handle, out string busId) &&
                PciAddress.TryParse(busId, out PciAddress address)) {

                devices.Add((address, handle));
            }
        }

        return devices;
    }
}
#endif
