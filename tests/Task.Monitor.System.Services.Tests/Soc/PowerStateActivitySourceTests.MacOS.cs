#if __APPLE__
using System.Runtime.InteropServices;
using Task.Monitor.System.Services.Soc;
using Xunit.Abstractions;

namespace Task.Monitor.System.Services.Tests.Soc;

public sealed class PowerStateActivitySourceTests(ITestOutputHelper output)
{
    [SkippableFact]
    public void Ratio_Is_Null_After_Dispose()
    {
        Skip.IfNot(RuntimeInformation.ProcessArchitecture == Architecture.Arm64, "Needs Apple Silicon");

        PowerStateActivitySource source = new();
        source.Dispose();

        Assert.Null(source.Ratio([]));
    }

    [SkippableFact]
    public void Ratio_Reads_The_Driver_Power_State()
    {
        Skip.IfNot(RuntimeInformation.ProcessArchitecture == Architecture.Arm64, "Needs Apple Silicon");

        using PowerStateActivitySource source = new();

        Assert.True(source.IsPresent([]));

        double? first = source.Ratio([]);

        Thread.Sleep(350);

        double? polled = source.Ratio([]);

        output.WriteLine($"{source.Kind}: first {first}, polled {polled}");

        Assert.InRange(first!.Value, 0, 1);
        Assert.InRange(polled!.Value, 0, 1);
    }
}
#endif
