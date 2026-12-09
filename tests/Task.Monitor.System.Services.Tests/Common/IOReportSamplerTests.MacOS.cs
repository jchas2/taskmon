#if __APPLE__
using System.Runtime.InteropServices;
using Task.Monitor.Interop.Mach;
using Task.Monitor.System.Native;
using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.Tests.Common;

public sealed class IOReportSamplerTests
{
    private const string EnergyModel = "Energy Model";

    [SkippableFact]
    public void EnsureSubscribed_Fails_When_The_Filter_Rejects_Everything()
    {
        Skip.IfNot(RuntimeInformation.ProcessArchitecture == Architecture.Arm64, "Needs Apple Silicon");

        using IOReportSampler sampler = new(
            nameof(IOReportSamplerTests),
            [(EnergyModel, null)],
            channelFilter: (_, _, _) => false,
            extraChannels: null);

        Assert.False(sampler.EnsureSubscribed());
        Assert.Equal("NOT FOUND, none of the IOReport channel groups", sampler.Diagnostic);
    }

    [SkippableFact]
    public void EnsureSubscribed_Keeps_Only_The_Channels_The_Filter_Accepts()
    {
        Skip.IfNot(RuntimeInformation.ProcessArchitecture == Architecture.Arm64, "Needs Apple Silicon");

        using IOReportSampler sampler = new(
            nameof(IOReportSamplerTests),
            [(EnergyModel, null)],
            channelFilter: (_, _, name) => name == "CPU Energy",
            extraChannels: null);

        Assert.True(sampler.EnsureSubscribed());
        Assert.Equal("CPU Energy", Assert.Single(SampleTwice(sampler)).Name);
    }

    [SkippableFact]
    public void EnsureSubscribed_Merges_The_Extra_Channels()
    {
        Skip.IfNot(RuntimeInformation.ProcessArchitecture == Architecture.Arm64, "Needs Apple Silicon");

        static nint CopyEnergyModel()
        {
            using CFScope group = new(CFConvert.CreateString(EnergyModel));

            return IOReport.IOReportCopyChannelsInGroup(
                group,
                nint.Zero,
                0,
                0,
                0);
        }

        using IOReportSampler sampler = new(
            nameof(IOReportSamplerTests),
            [],
            channelFilter: null,
            extraChannels: CopyEnergyModel);

        Assert.True(sampler.EnsureSubscribed());
        Assert.Contains(SampleTwice(sampler), channel => channel.Group == EnergyModel && channel.Name == "CPU Energy");
    }

    [SkippableFact]
    public void EnsureSubscribed_Names_The_Missing_Groups()
    {
        Skip.IfNot(RuntimeInformation.ProcessArchitecture == Architecture.Arm64, "Needs Apple Silicon");

        using IOReportSampler sampler = new(nameof(IOReportSamplerTests), (EnergyModel, null), ("No Such Group", "Nothing"));

        Assert.True(sampler.EnsureSubscribed());
        Assert.Equal("OK, missing No Such Group/Nothing", sampler.Diagnostic);
    }

    private static List<IOReportChannelSample> SampleTwice(IOReportSampler sampler)
    {
        sampler.Sample();
        Thread.Sleep(100);

        return sampler.Sample()!;
    }
}
#endif
