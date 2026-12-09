#if __APPLE__
using Task.Monitor.System.Services.Common;
using Task.Monitor.System.Services.Npu;

namespace Task.Monitor.System.Services.Soc;

internal interface INeuralEngineActivitySource
{
    bool IsPresent(IReadOnlyList<IOReportChannelSample> channels);

    NpuActivityKind Kind { get; }

    string Name { get; }

    double? Ratio(IReadOnlyList<IOReportChannelSample> channels);
}
#endif
