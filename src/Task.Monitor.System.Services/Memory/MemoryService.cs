using System.Diagnostics;

namespace Task.Monitor.System.Services.Memory;

public sealed partial class MemoryService : WorkerService
{
    private const int BytesPerMegabyte = 1024 * 1024;

    private MemorySpecs memorySpecs = new();

    private void LogDevices(MemorySpecs specs)
    {
        foreach (MemoryDevice device in specs.Devices) {
            Trace.WriteLine(device.SizeInMegabytes == 0
                ? $"{ServiceName}: slot {device.Slot} {device.DeviceLocator}, empty"
                : $"{ServiceName}: slot {device.Slot} {device.DeviceLocator}, {device.SizeInMegabytes} MB " +
                  $"{device.MemoryType} {device.FormFactor}, {device.Speed} MT/s (configured {device.ConfiguredClockSpeed}), " +
                  $"{device.Manufacturer} {device.PartNumber}");
        }
    }

    protected override void OnDoWork(CancellationToken cancellationToken)
    {
        MemoryInfo memoryInfo = new();
        memoryInfo.Specs = memorySpecs;

        OnDoWorkMemoryMetrics(memoryInfo);
        OnDoWorkMemoryCompressionMetrics(memoryInfo);
        OnDoWorkPressureMetrics(memoryInfo);
        Publish(memoryInfo);
    }

    protected override void OnStart()
    {
        OnStartMemorySpecs(memorySpecs);
        LogDevices(memorySpecs);
        OnStartPressureMetrics();
    }

    partial void OnStartPressureMetrics();

    protected override void OnStop() =>
        OnStopPressureMetrics();

    partial void OnStopPressureMetrics();

    // Stands in for the memory devices when the firmware lists none, showing the total alone.
    internal static MemoryDevice SystemMemoryDevice(ulong totalBytes) => new() {
        SizeInMegabytes      = (uint)(totalBytes / BytesPerMegabyte),
        Speed                = 0,
        ConfiguredClockSpeed = 0,
        Slot                 = 0,
        MemoryType           = "Unknown",
        FormFactor           = "Unknown",
        DeviceLocator        = "System Memory",
        BankLocator          = Constants.NotAvailable,
        Manufacturer         = Constants.NotAvailable,
        SerialNumber         = Constants.NotAvailable,
        PartNumber           = Constants.NotAvailable
    };
}
