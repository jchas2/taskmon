#if __APPLE__
using Task.Monitor.Interop.Mach;
using Task.Monitor.System.Native;
using Task.Monitor.System.Services.Common;
using Task.Monitor.System.Services.Npu;

namespace Task.Monitor.System.Services.Soc;

internal sealed class PowerStateActivitySource : INeuralEngineActivitySource, IDisposable
{
    private const string CurrentPowerState = "CurrentPowerState";
    private const string PowerManagement   = "IOPowerManagement";

    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(100);

    private readonly Lock   @lock = new();
    private readonly uint[] services;
    private readonly nint   powerManagementKey;
    private readonly nint   currentPowerStateKey;

    private Timer? timer;
    private int    polls;
    private int    powered;
    private bool   disposed;

    public PowerStateActivitySource()
    {
        services             = FindServices();
        powerManagementKey   = CFConvert.CreateString(PowerManagement);
        currentPowerStateKey = CFConvert.CreateString(CurrentPowerState);

        Kind = services.Any(IsExclave) ? NpuActivityKind.OnOff : NpuActivityKind.Powered;
    }

    public void Dispose()
    {
        lock (@lock) {
            if (disposed) {
                return;
            }

            disposed = true;
            timer?.Dispose();

            foreach (uint service in services) {
                IOKit.IOObjectRelease(service);
            }

            CoreFoundation.CFRelease(powerManagementKey);
            CoreFoundation.CFRelease(currentPowerStateKey);
        }
    }

    private static uint[] FindServices()
    {
        nint matching = IOKit.IOServiceMatching(SocService.NeuralEngineDriver);
        int  result   = IOKit.IOServiceGetMatchingServices(0, matching, out nint iteratorRef);

        using IOObjectScope iterator = new(iteratorRef);

        if (result != 0 || iterator.IsNull) {
            return [];
        }

        List<uint> found = [];
        uint       entry;

        while ((entry = IOKit.IOIteratorNext(iterator)) != 0) {
            found.Add(entry);
        }

        return [.. found];
    }

    private bool? IsAnyPowered()
    {
        bool? any = null;

        foreach (uint service in services) {
            using CFScope management = new(IOKit.IORegistryEntrySearchCFProperty(
                service,
                IOKit.IOServicePlane,
                powerManagementKey,
                nint.Zero,
                0));

            if (management.IsNull || CoreFoundation.CFGetTypeID(management) != CoreFoundation.CFDictionaryGetTypeID()) {
                continue;
            }

            nint state = CoreFoundation.CFDictionaryGetValue(management, currentPowerStateKey);

            if (state != nint.Zero) {
                any = any == true || CFConvert.GetInt64(state) > 0;
            }
        }

        return any;
    }

    // An engine run inside an exclave is kept powered by background ML services, so only whether
    // it is on means anything.
    private static bool IsExclave(uint service) =>
        IOKitProperties.SearchProperty(service, "IOExclaveProxy") is true
        || IOKitProperties.SearchProperty(service, "IONameMatched") is string name
        && name.Contains("exclave", StringComparison.OrdinalIgnoreCase);

    public bool IsPresent(IReadOnlyList<IOReportChannelSample> channels) => services.Length > 0;

    public NpuActivityKind Kind { get; }

    public string Name => "Power state";

    private void Poll()
    {
        lock (@lock) {
            if (disposed || IsAnyPowered() is not { } state) {
                return;
            }

            polls++;

            if (state) {
                powered++;
            }
        }
    }

    public double? Ratio(IReadOnlyList<IOReportChannelSample> channels)
    {
        lock (@lock) {
            if (disposed || services.Length == 0) {
                return null;
            }

            timer ??= new Timer(
                _ => Poll(),
                null,
                PollInterval,
                PollInterval);

            if (polls == 0) {
                return IsAnyPowered() is { } state ? (state ? 1 : 0) : null;
            }

            double ratio = (double)powered / polls;

            polls   = 0;
            powered = 0;

            return ratio;
        }
    }
}
#endif
