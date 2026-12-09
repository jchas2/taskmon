#if __APPLE__
using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.Power.Providers.MacOS;

internal sealed class ClpcEnergyPowerProvider(IOReportSampler sampler, ClpcDriver? driver) : IReadingProvider<PowerReading>
{
    private IReadOnlyList<ClpcReport>? delivered;

    public string Diagnostic { get; private set; } = string.Empty;

    public string Name => "AppleCLPC";

    // IOReport leaves out a channel whose ID the driver does not know, so two samples show which of the
    // described reports are real.
    private IReadOnlyList<ClpcReport> Probe(IReadOnlyList<ClpcReport> reports)
    {
        if (!sampler.EnsureSubscribed()) {
            return [];
        }

        sampler.Sample();

        HashSet<string> names = sampler.Sample()?
            .Where(delta => delta.Group == ClpcDriver.Group)
            .Select(delta => delta.Name)
            .ToHashSet() ?? [];

        return reports.Where(report => names.Contains(report.Name)).ToList();
    }

    public IEnumerable<PowerReading> Read()
    {
        if (delivered is not { Count: > 0 } reports || sampler.Sample(out double seconds) is not { } deltas) {
            return [];
        }

        return ToReadings(deltas, reports, seconds);
    }

    internal static List<PowerReading> ToReadings(
        IReadOnlyList<IOReportChannelSample> deltas,
        IReadOnlyList<ClpcReport>            reports,
        double                               seconds)
    {
        List<PowerReading> readings = [];

        if (seconds <= 0) {
            return readings;
        }

        foreach (IOReportChannelSample delta in deltas) {
            if (delta.Group != ClpcDriver.Group
                || delta.Value < 0
                || reports.FirstOrDefault(report => report.Name == delta.Name) is not { } report
                || IOReportEnergyPowerProvider.ToJoules(delta.Value, delta.Unit) is not { } joules) {
                continue;
            }

            readings.Add(new PowerReading {
                Component = report.Component,
                Rail      = report.Rail,
                Watts     = joules / seconds,
                Source    = PowerSource.Clpc
            });
        }

        return readings;
    }

    public bool TryInitialise()
    {
        if (driver is null) {
            Diagnostic = "NOT FOUND, no AppleCLPC driver";
            return false;
        }

        if (driver.Reports is not { } reports) {
            Diagnostic = $"NOT LISTED, {driver.Bundle} on macOS {driver.OsMajor}";
            return false;
        }

        delivered ??= Probe(reports);

        string chips = ClpcReportTable.ChipsOf(driver.Bundle);
        string label = chips.Length > 0 ? $"{driver.Bundle} ({chips})" : driver.Bundle;

        Diagnostic = delivered.Count > 0
            ? $"OK, {label} on macOS {driver.OsMajor}, {delivered.Count} of {reports.Count} reports"
            : $"FAILED, {label} on macOS {driver.OsMajor} delivered none of its {reports.Count} reports, {sampler.Diagnostic}";

        return delivered.Count > 0;
    }
}
#endif
