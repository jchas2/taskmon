#if __LINUX__
using System.Diagnostics;
using Task.Monitor.System.Services.Gpu;

namespace Task.Monitor.System.Services.Process;

public partial class ProcessService
{
    private void LogFirstSample(int read, Dictionary<int, int> readFailures)
    {
        Trace.WriteLine(read > 0
            ? $"{ServiceName}: /proc OK, {read} processes read"
            : $"{ServiceName}: /proc FAILED, no processes could be read");

        if (readFailures.Count > 0) {
            Trace.WriteLine(
                $"{ServiceName}: {readFailures.Values.Sum()} processes could not be read: {DescribeFailures(readFailures)}");
        }
    }

    private void OnDoWorkProcessMetrics(ProcessMetrics metrics, ProcessSpecs specs)
    {
        Dictionary<int, int>? readFailures = IsFirstCycle ? new() : null;
        List<ProcessSample>   samples      = sampleReader.ReadAll(readFailures);

        if (readFailures != null) {
            LogFirstSample(samples.Count, readFailures);
        }

        Dictionary<int, double> gpuPercentByPid =
            GetLatest<GpuInfo>()?.Metrics.ProcessPercentTime ?? noGpuPercent;

        BuildMetrics(
            metrics,
            specs,
            samples,
            gpuPercentByPid);
    }
}
#endif
