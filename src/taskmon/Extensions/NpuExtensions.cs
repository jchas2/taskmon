using System.Globalization;
using Task.Monitor.Resources;
using Task.Monitor.System.Services.Npu;

namespace Task.Monitor.Extensions;

public static class NpuExtensions
{
    public static string ToDisplayName(this NpuDevice device) =>
        device.Description is { Length: > 0 }
            ? string.Format(
                CultureInfo.CurrentCulture,
                Strings.NpuDisplayName,
                device.Index,
                device.Description)
            : string.Format(CultureInfo.CurrentCulture, Strings.NpuDisplayNameShort, device.Index);

    public static string ToNpuActivity(this NpuDeviceMetrics device, string percentage) => device.Kind switch {
        NpuActivityKind.Powered => string.Format(CultureInfo.CurrentCulture, Strings.NpuPowered, percentage),
        NpuActivityKind.OnOff   => device.ActiveRatio > 0 ? Strings.NpuOn : Strings.NpuIdle,
                              _ => percentage
    };

    public static string ToNpuCoresText(this NpuDevice device) =>
        string.Format(CultureInfo.CurrentCulture, Strings.NpuCores, device.Cores);

    public static string ToNpuPercentage(this NpuDeviceMetrics device) => device.ToNpuActivity($"{device.ActiveRatio:000.0%}");
}
