namespace Task.Monitor.System.Services.Npu;

public sealed class NpuDeviceMetrics
{
    public int             Index       { get; set; }
    public double          ActiveRatio { get; set; }
    public NpuActivityKind Kind        { get; set; }
    public string          Source      { get; set; } = string.Empty;
}
