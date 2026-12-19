#if __APPLE__
using Task.Monitor.System.Services.Npu;

namespace Task.Monitor.System.Services.Soc;

internal readonly record struct NeuralEngineActivitySample(double Ratio, NpuActivityKind Kind, string Source);
#endif
