#if __LINUX__
using Task.Monitor.System.Native;
using Task.Monitor.System.Services.Gpu;

namespace Task.Monitor.System.Services.Common;

internal sealed record NvmlGpu(nint Handle, string GpuId, string DevicePath);

internal sealed class NvmlSession : IDisposable
{
    private const uint   NvidiaVendorId = 0x10DE;
    private const string SysBusPci      = "/sys/bus/pci/devices";

    private NvmlSession(List<NvmlGpu> gpus) => Gpus = gpus;

    public void Dispose() => NvmlLibrary.Shutdown();

    public IReadOnlyList<NvmlGpu> Gpus { get; }

    public static NvmlSession? Open(IReadOnlyList<GpuDevice> gpus, out string diagnostic)
    {
        if (!gpus.Any(gpu => gpu.VendorId == NvidiaVendorId)) {
            diagnostic = "NOT FOUND, no NVIDIA GPU";
            return null;
        }

        if (!NvmlLibrary.Initialize(out diagnostic)) {
            return null;
        }

        List<NvmlGpu> listed = [.. NvmlDevices.List(out _).Select(device => new NvmlGpu(
            device.Handle,
            device.Address.ToLuid().ToString(),
            Path.Combine(SysBusPci, device.Address.ToString())))];

        if (listed.Count == 0) {
            NvmlLibrary.Shutdown();
            diagnostic = "NOT FOUND, NVML lists no GPU on PCI";
            return null;
        }

        diagnostic = string.Empty;
        return new NvmlSession(listed);
    }
}

internal static class NvmlDevices
{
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
