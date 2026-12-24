#if __LINUX__
using System.Diagnostics;
using System.Globalization;
using Task.Monitor.System.Native;
using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.Gpu;

public partial class GpuService
{
    private const string AmdGpuDriver          = "amdgpu";
    private const double BytesPerMegabyte      = 1024.0 * 1024.0;
    private const uint   IntelVendorId         = 0x8086;
    private const string IntegratedAdapterType = "Integrated";
    private const string KernelRelease         = "/proc/sys/kernel/osrelease";
    private const string MemInfoPath           = "/proc/meminfo";
    private const uint   NvidiaVendorId        = 0x10DE;
    private const string RenderNodePattern     = "renderD*";
    private const string SysBusPci             = "/sys/bus/pci/devices";
    private const string SysClassDrm           = "/sys/class/drm";

    // Linux has no LUID for a GPU that isn't on PCI,
    // so those count up from here, by DRM card number.
    private const long NonPciLuidBase = 1L << 48;

    // Display controllers that a VM has been given.
    private static readonly HashSet<string> PassthroughDrivers = new(StringComparer.Ordinal) { "pci-stub", "vfio-pci" };

    private bool nvmlInitialised;
    private bool nvmlTried;

    private LinuxAdapter BuildAdapter(
        int                             index,
        string                          devicePath,
        PciAddress?                     address,
        long                            cardNumber,
        IReadOnlyDictionary<long, nint> nvmlHandles,
        long                            memTotal)
    {
        string  name   = Path.GetFileName(devicePath);
        string? driver = ReadDriverName(devicePath);
        long    luid   = address?.ToLuid() ?? NonPciLuidBase + cardNumber;
        nint    nvml   = nvmlHandles.GetValueOrDefault(luid);

        Dictionary<string, string> udev = address is { } pci ? UdevData.Read($"+pci:{pci}") : new(StringComparer.Ordinal);

        uint vendorId          = ReadHex(Path.Combine(devicePath, "vendor"));
        uint subsystemVendorId = ReadHex(Path.Combine(devicePath, "subsystem_vendor"));
        uint subsystemDeviceId = ReadHex(Path.Combine(devicePath, "subsystem_device"));

        long dedicated = nvml != nint.Zero && NvmlLibrary.TryGetMemory(nvml, out long nvmlTotal, out _)
            ? nvmlTotal
            : SysFs.ReadLong(Path.Combine(devicePath, "mem_info_vram_total")) ?? 0;

        string adapterType = ParseAdapterType(vendorId, address, dedicated);

        GpuDevice device = new();
        device.Index                = index;
        device.AdapterLuid          = luid;
        device.VendorId             = vendorId;
        device.DeviceId             = ReadHex(Path.Combine(devicePath, "device"));
        device.SubSysId             = (subsystemDeviceId << 16) | subsystemVendorId;
        device.Revision             = ReadHex(Path.Combine(devicePath, "revision"));
        device.Vendor               = GpuDeviceParser.DecodeVendor(vendorId) is { } vendor && vendor != Constants.NotAvailable
            ? vendor
            : UdevData.GetText(udev, "ID_VENDOR_FROM_DATABASE") ?? Constants.NotAvailable;
        device.Description          = (nvml != nint.Zero && NvmlLibrary.TryGetName(nvml, out string nvmlName) ? nvmlName : null) ??
            UdevData.GetText(udev, "ID_MODEL_FROM_DATABASE") ??
            driver ??
            Constants.NotAvailable;
        device.AdapterType          = adapterType;
        device.DedicatedVideoMemory = dedicated;
        device.SharedSystemMemory   = SysFs.ReadLong(Path.Combine(devicePath, "mem_info_gtt_total")) ??
            (adapterType == IntegratedAdapterType ? memTotal : 0);
        device.DriverVersion        = ReadDriverVersion(driver, nvml);

        bool isAmdGpu = driver == AmdGpuDriver;

        return new LinuxAdapter(device, name) {
            BusyPercentPath = isAmdGpu ? ExistingPath(devicePath, "gpu_busy_percent") : null,
            GttUsedPath     = isAmdGpu ? ExistingPath(devicePath, "mem_info_gtt_used") : null,
            VramUsedPath    = isAmdGpu ? ExistingPath(devicePath, "mem_info_vram_used") : null,
            NvmlHandle      = nvml
        };
    }

    private static List<(string DevicePath, PciAddress? Address, long CardNumber)> EnumerateDevices()
    {
        List<(string DevicePath, PciAddress? Address, long CardNumber)> found = [];
        HashSet<string>                                                 seen  = new(StringComparer.Ordinal);

        // GPUs on PCI are display controllers, class 0x03. 
        foreach (string entry in EnumerateEntries(SysBusPci)) {
            if (SysFs.ReadText(Path.Combine(entry, "class")) is not { } pciClass ||
                !pciClass.StartsWith("0x03", StringComparison.Ordinal) ||
                !PciAddress.TryParse(Path.GetFileName(entry), out PciAddress address) ||
                SysFs.ResolveLink(entry) is not { } devicePath ||
                PassthroughDrivers.Contains(ReadDriverName(devicePath) ?? string.Empty)) {

                continue;
            }

            seen.Add(devicePath);
            found.Add((devicePath, address, -1));
        }

        // A GPU built into an ARM SoC shows only as a DRM card.
        foreach (string card in EnumerateEntries(SysClassDrm)) {
            if (!TryParseCardNumber(Path.GetFileName(card), out long cardNumber) ||
                SysFs.ResolveLink(Path.Combine(card, "device")) is not { } devicePath ||
                seen.Contains(devicePath) ||
                !HasRenderNode(devicePath)) {

                continue;
            }

            // A render node on PCI outside the display class, such as a compute card.
            PciAddress? address = PciAddress.TryParse(Path.GetFileName(devicePath), out PciAddress pci) 
                ? pci 
                : null;

            seen.Add(devicePath);
            found.Add((devicePath, address, cardNumber));
        }

        found.Sort((left, right) => (left.Address, right.Address) switch {
            ({ } leftAddress, { } rightAddress) => leftAddress.ToLuid().CompareTo(rightAddress.ToLuid()),
            ({ }, null)                         => -1,
            (null, { })                         => 1,
                                              _ => left.CardNumber.CompareTo(right.CardNumber)
        });

        return found;
    }

    private static string[] EnumerateEntries(string folder)
    {
        try {
            return Directory.Exists(folder) ? Directory.GetFileSystemEntries(folder) : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            return [];
        }
    }

    private Dictionary<long, nint> EnumerateNvmlDevices()
    {
        Dictionary<long, nint> handles = new();

        if (!nvmlInitialised) {
            return handles;
        }

        int count = NvmlLibrary.DeviceCount();

        for (int i = 0; i < count; i++) {
            if (NvmlLibrary.TryGetHandle(i, out nint handle) &&
                NvmlLibrary.TryGetBusId(handle, out string busId) &&
                PciAddress.TryParse(busId, out PciAddress address)) {

                handles[address.ToLuid()] = handle;
            }
        }

        Trace.WriteLine($"{nameof(GpuService)}: NVML OK, {handles.Count} of {count} devices on PCI");

        return handles;
    }

    private static string? ExistingPath(string devicePath, string file)
    {
        string path = Path.Combine(devicePath, file);

        return File.Exists(path) ? path : null;
    }

    private static bool HasRenderNode(string devicePath)
    {
        // Simple framebuffer drivers, which only show the firmware's boot display, have none.
        string drm = Path.Combine(devicePath, "drm");

        try {
            return Directory.Exists(drm) && Directory.EnumerateFileSystemEntries(drm, RenderNodePattern).Any();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) {
            return false;
        }
    }

    private void InitialiseNvml(IEnumerable<string> devicePaths)
    {
        // NVML loads only when there is an NVIDIA GPU, and stays loaded until the service stops.
        if (nvmlTried || !devicePaths.Any(path => ReadHex(Path.Combine(path, "vendor")) == NvidiaVendorId)) {
            return;
        }

        nvmlTried       = true;
        nvmlInitialised = NvmlLibrary.Initialize(out string diagnostic);

        Trace.WriteLine($"{nameof(GpuService)}: NVML {diagnostic}");
    }

    private void OnStartGpuSpecs(GpuSpecs specs)
    {
        List<(string DevicePath, PciAddress? Address, long CardNumber)> devices = EnumerateDevices();

        InitialiseNvml(devices.Select(device => device.DevicePath));

        Dictionary<long, nint> nvmlHandles = EnumerateNvmlDevices();
        long                   memTotal    = ReadMemTotal();
        List<LinuxAdapter>     built       = [];

        foreach ((string devicePath, PciAddress? address, long cardNumber) in devices) {
            LinuxAdapter adapter = BuildAdapter(
                built.Count,
                devicePath,
                address,
                cardNumber,
                nvmlHandles,
                memTotal);

            GpuDevice device = adapter.Device;

            Trace.WriteLine(
                $"{ServiceName}: adapter {device.Index} {device.Description}, {device.VendorId:X4}:{device.DeviceId:X4}, " +
                $"{device.AdapterType}, {device.DedicatedVideoMemory / BytesPerMegabyte:0} MB, driver {device.DriverVersion}");

            built.Add(adapter);
            specs.Devices.Add(device);
        }

        Trace.WriteLine($"{ServiceName}: {SysBusPci} and {SysClassDrm} OK, {built.Count} adapters");

        adapters             = built;
        specs.TotalGpuMemory = specs.Devices.Sum(device => device.DedicatedVideoMemory);
    }

    internal static string ParseAdapterType(uint vendorId, PciAddress? address, long dedicatedVideoMemory)
    {
        // DecodeAdapterType names virtual GPUs, and splits the rest at 512 MB of VRAM, as on Windows.
        string decoded = GpuDeviceParser.DecodeAdapterType(0, vendorId, dedicatedVideoMemory);

        return decoded == "Virtual" ? decoded : (vendorId, address) switch {
            (_, null)                       => IntegratedAdapterType,
            (NvidiaVendorId, _)             => GpuDeviceParser.DiscreteAdapterType,
            (IntelVendorId, { Bus: 0 })     => IntegratedAdapterType,
            (IntelVendorId, _)              => GpuDeviceParser.DiscreteAdapterType,
            _ when dedicatedVideoMemory > 0 => decoded,
                                          _ => Constants.NotAvailable
        };
    }

    private static string? ReadDriverName(string devicePath) =>
        SysFs.ResolveLink(Path.Combine(devicePath, "driver")) is { } driverPath ? Path.GetFileName(driverPath) : null;

    private static string ReadDriverVersion(string? driver, nint nvml)
    {
        // An in-tree driver's version is the kernel's; NVIDIA's module has its own.
        if (nvml != nint.Zero && NvmlLibrary.TryGetDriverVersion(out string nvmlVersion)) {
            return nvmlVersion;
        }

        if (driver == null) {
            return Constants.NotAvailable;
        }

        return SysFs.ReadText($"/sys/module/{driver}/version") ?? SysFs.ReadText(KernelRelease) ?? Constants.NotAvailable;
    }

    private static uint ReadHex(string path) =>
        SysFs.ReadText(path) is { } text &&
        uint.TryParse(
            text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? text.AsSpan(2) : text.AsSpan(),
            NumberStyles.AllowHexSpecifier,
            CultureInfo.InvariantCulture,
            out uint value)
            ? value
            : 0;

    private static long ReadMemTotal()
    {
        byte[] buffer = new byte[4096];
        int    length = ProcFs.Read(MemInfoPath, ref buffer, out _);

        return length > 0 && ProcFs.TryGetValue(
            buffer.AsSpan(0, length),
            "MemTotal:"u8,
            0,
            out long kilobytes)
            ? kilobytes * 1024
            : 0;
    }

    internal static bool TryParseCardNumber(string name, out long cardNumber)
    {
        cardNumber = 0;

        return name.StartsWith("card", StringComparison.Ordinal) &&
            long.TryParse(
                name.AsSpan("card".Length),
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out cardNumber);
    }
}
#endif
