#if __LINUX__
using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.Gpu;

// Notices a GPU, or a driver for one, coming or going.
internal sealed class GpuDeviceWatch(string pciDevicesPath, string drmFolder)
{
    // Each line of the PCI list holds the slot, the IDs, the interrupt, then seven addresses and
    // seven sizes, and ends with the driver, if there is one.
    private const int DriverWord = 17;
    private const int IdsWord    = 1;
    private const int SlotWord   = 0;

    private const string RenderNodePrefix = "renderD";

    private byte[] pciDevices = new byte[16384];

    private int latest;
    private int scanned;

    public GpuDeviceWatch() : this("/proc/bus/pci/devices", "/sys/class/drm") { }

    public bool HasChanged()
    {
        int  current = Read();
        bool settled = current == latest;

        latest = current;

        return settled && current != scanned;
    }

    public void MarkScanned()
    {
        scanned = Read();
        latest  = scanned;
    }

    private int Read()
    {
        HashCode           hash   = new();
        int                length = ProcFs.Read(pciDevicesPath, ref pciDevices, out _);
        ReadOnlySpan<byte> rest   = pciDevices.AsSpan(0, Math.Max(0, length));

        // The interrupt and addresses are left out, as they can change while a device is in use.
        while (!rest.IsEmpty) {
            int                end  = rest.IndexOf((byte)'\n');
            ReadOnlySpan<byte> line = end < 0 ? rest : rest[..end];

            hash.AddBytes(ProcFs.GetWord(line, SlotWord));
            hash.AddBytes(ProcFs.GetWord(line, IdsWord));
            hash.AddBytes(ProcFs.GetWord(line, DriverWord));
            hash.Add('\n');

            rest = end < 0 ? default : rest[(end + 1)..];
        }

        // A GPU built into an ARM SoC shows only here. The folder also lists each card's monitor
        // connectors, which don't count.
        foreach (string entry in SysFs.ListEntries(drmFolder)) {
            string name = Path.GetFileName(entry);

            if (name.StartsWith(RenderNodePrefix, StringComparison.Ordinal) || GpuService.TryParseCardNumber(name, out _)) {
                hash.Add(name, StringComparer.Ordinal);
            }
        }

        return hash.ToHashCode();
    }
}
#endif
