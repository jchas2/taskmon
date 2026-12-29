#if __LINUX__
using System.Runtime.InteropServices;
using Task.Monitor.Interop.Linux;

namespace Task.Monitor.System.Native;

public static unsafe class NvmlLibrary
{
    private const double PercentPerFraction = 100.0;

    public static void AddProcessSamples(
        ReadOnlySpan<Nvml.ProcessUtilizationSample> samples,
        ref ulong                                   lastSeenTimeStamp,
        IDictionary<int, double>                    fractionByPid)
    {
        // Keeps each process's busiest engine from the samples NVML took since lastSeenTimeStamp, as a
        // fraction, and moves lastSeenTimeStamp to the newest sample.
        ulong newest = lastSeenTimeStamp;

        foreach (Nvml.ProcessUtilizationSample sample in samples) {
            if (sample.TimeStamp <= lastSeenTimeStamp || sample.Pid == 0) {
                continue;
            }

            uint   busiest  = Math.Max(sample.SmUtil, Math.Max(sample.EncUtil, sample.DecUtil));
            double fraction = Math.Clamp(busiest / PercentPerFraction, 0.0, 1.0);
            int    pid      = (int)sample.Pid;

            fractionByPid[pid] = Math.Max(fractionByPid.TryGetValue(pid, out double seen) ? seen : 0.0, fraction);
            newest             = Math.Max(newest, sample.TimeStamp);
        }

        lastSeenTimeStamp = newest;
    }

    public static int DeviceCount() =>
        Nvml.nvmlDeviceGetCount_v2(out uint count) == Nvml.Success ? (int)count : 0;

    // NVML_TEMPERATURE_THRESHOLD_SHUTDOWN or _SLOWDOWN; a GPU without one answers NOT_SUPPORTED.
    public static double? GetTemperatureThreshold(nint handle, int thresholdType) =>
        Nvml.nvmlDeviceGetTemperatureThreshold(handle, thresholdType, out uint value) == Nvml.Success && value > 0
            ? value
            : null;

    public static bool Initialize(out string diagnostic)
    {
        try {
            int status = Nvml.nvmlInit_v2();

            diagnostic = status == Nvml.Success
                ? "OK"
                : $"FAILED, {nameof(Nvml.nvmlInit_v2)} returned NVML status {status}";

            return status == Nvml.Success;
        }
        catch (DllNotFoundException) {
            diagnostic = $"NOT FOUND, {Nvml.LibNvidiaMl} is not installed";
            return false;
        }
        catch (EntryPointNotFoundException) {
            diagnostic = $"FAILED, {Nvml.LibNvidiaMl} has no {nameof(Nvml.nvmlInit_v2)}";
            return false;
        }
    }

    public static void Shutdown()
    {
        try {
            Nvml.nvmlShutdown();
        }
        catch (DllNotFoundException) { /* Driver removed */ }
    }

    public static bool TryGetBusId(nint handle, out string busId)
    {
        Nvml.PciInfo pci = default;

        busId = Nvml.nvmlDeviceGetPciInfo_v3(handle, &pci) == Nvml.Success
            ? Marshal.PtrToStringUTF8((nint)pci.BusId) ?? string.Empty
            : string.Empty;

        return busId.Length > 0;
    }

    public static bool TryGetDriverVersion(out string version)
    {
        byte* buffer = stackalloc byte[Nvml.DriverVersionBufferSize];

        version = Nvml.nvmlSystemGetDriverVersion(buffer, Nvml.DriverVersionBufferSize) == Nvml.Success
            ? Marshal.PtrToStringUTF8((nint)buffer) ?? string.Empty
            : string.Empty;

        return version.Length > 0;
    }

    public static bool TryGetHandle(int index, out nint handle) =>
        Nvml.nvmlDeviceGetHandleByIndex_v2((uint)index, out handle) == Nvml.Success && handle != nint.Zero;

    public static bool TryGetMemory(nint handle, out long totalBytes, out long usedBytes)
    {
        Nvml.Memory memory = default;

        bool read = Nvml.nvmlDeviceGetMemoryInfo(handle, &memory) == Nvml.Success;

        totalBytes = read ? (long)memory.Total : 0;
        usedBytes  = read ? (long)memory.Used : 0;

        return read && totalBytes > 0;
    }

    public static bool TryGetName(nint handle, out string name)
    {
        byte* buffer = stackalloc byte[Nvml.DeviceNameBufferSize];

        name = Nvml.nvmlDeviceGetName(handle, buffer, Nvml.DeviceNameBufferSize) == Nvml.Success
            ? Marshal.PtrToStringUTF8((nint)buffer)?.Trim() ?? string.Empty
            : string.Empty;

        return name.Length > 0;
    }

    public static bool TryGetPowerWatts(nint handle, out double watts)
    {
        bool read = Nvml.nvmlDeviceGetPowerUsage(handle, out uint milliwatts) == Nvml.Success;

        watts = read ? milliwatts / 1000.0 : 0;
        return read && watts is >= 0 and < 2000;
    }

    public static bool TryGetProcessUtilization(nint handle, ref ulong lastSeenTimeStamp, IDictionary<int, double> fractionByPid)
    {
        uint count = 0;

        int status = Nvml.nvmlDeviceGetProcessUtilization(
            handle,
            null,
            &count,
            lastSeenTimeStamp);

        if (status == Nvml.ErrorNotFound) {
            return true;
        }

        if (status is not (Nvml.Success or Nvml.ErrorInsufficientSize)) {
            return false;
        }

        if (count == 0) {
            return true;
        }

        Nvml.ProcessUtilizationSample[] samples = new Nvml.ProcessUtilizationSample[count];

        fixed (Nvml.ProcessUtilizationSample* buffer = samples) {
            status = Nvml.nvmlDeviceGetProcessUtilization(
                handle,
                buffer,
                &count,
                lastSeenTimeStamp);
        }

        if (status == Nvml.ErrorNotFound) {
            return true;
        }

        if (status != Nvml.Success) {
            return false;
        }

        AddProcessSamples(
            samples.AsSpan(0, (int)Math.Min(count, (uint)samples.Length)),
            ref lastSeenTimeStamp,
            fractionByPid);

        return true;
    }

    public static bool TryGetTemperature(nint handle, out double celsius)
    {
        bool read = Nvml.nvmlDeviceGetTemperature(handle, Nvml.TemperatureGpu, out uint value) == Nvml.Success;

        celsius = read ? value : 0;
        return read;
    }

    public static bool TryGetUtilization(nint handle, out double fraction)
    {
        Nvml.Utilization utilization = default;

        bool read = Nvml.nvmlDeviceGetUtilizationRates(handle, &utilization) == Nvml.Success;

        fraction = read 
            ? Math.Clamp(utilization.Gpu / PercentPerFraction, 0.0, 1.0) 
            : 0.0;
        
        return read;
    }
}
#endif
