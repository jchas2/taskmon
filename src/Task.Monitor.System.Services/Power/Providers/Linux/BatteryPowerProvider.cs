#if __LINUX__
using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.Power.Providers.Linux;

internal sealed class BatteryPowerProvider(string root = BatteryPowerProvider.SysClassPowerSupply) : IReadingProvider<PowerReading>
{
    public const string SysClassPowerSupply = "/sys/class/power_supply";

    private const double MicrosSquaredPerUnit = 1_000_000_000_000.0;
    private const double MicrosPerUnit        = 1_000_000.0;

    private readonly List<string> batteries = [];

    private byte[] buffer = new byte[32];

    public string Diagnostic { get; private set; } = string.Empty;

    internal static bool IsSystemBattery(string supply) =>
        SysFs.ReadText(Path.Combine(supply, "type")) == "Battery" &&
        SysFs.ReadText(Path.Combine(supply, "scope")) != "Device";

    public string Name => "Battery";

    public IEnumerable<PowerReading> Read()
    {
        double total       = 0;
        bool   discharging = false;

        foreach (string battery in batteries) {
            int length = ProcFs.Read(Path.Combine(battery, "status"), ref buffer, out _);

            if (length <= 0 || !buffer.AsSpan(0, length).StartsWith("Discharging"u8)) {
                continue;
            }

            discharging  = true;
            total       += ReadWatts(battery) ?? 0;
        }

        if (discharging && total > 0) {
            yield return new PowerReading {
                Component = PowerComponent.System,
                Rail      = PowerRails.SystemBattery,
                Watts     = total,
                Source    = PowerSource.Battery
            };
        }
    }

    private double? ReadWatts(string battery)
    {
        if (ProcFs.ReadNumber(Path.Combine(battery, "power_now"), ref buffer) is { } microwatts && microwatts != 0) {
            return Math.Abs(microwatts) / MicrosPerUnit;
        }

        if (ProcFs.ReadNumber(Path.Combine(battery, "current_now"), ref buffer) is { } microamps &&
            ProcFs.ReadNumber(Path.Combine(battery, "voltage_now"), ref buffer) is { } microvolts) {

            return Math.Abs((double)microamps * microvolts) / MicrosSquaredPerUnit;
        }

        return null;
    }

    public bool TryInitialise()
    {
        batteries.AddRange(SysFs.ListEntries(root).Order(StringComparer.Ordinal).Where(IsSystemBattery));

        if (batteries.Count == 0) {
            Diagnostic = $"NOT FOUND, no system battery in {root}";
            return false;
        }

        return true;
    }
}
#endif
