#if __APPLE__
using Task.Monitor.System.Services.Common;
using Task.Monitor.System.Services.Power;
using Task.Monitor.System.Services.Power.Providers.MacOS;

namespace Task.Monitor.System.Services.Tests.Power;

public sealed class EnergyChannelFamilyTests
{
    [Fact]
    public void AddBlocks_Sums_The_Family_And_Ignores_Other_Units()
    {
        Dictionary<(PowerComponent, string), double> joules = new();

        EnergyChannelFamily.AddBlocks(
            [Delta("ANE0_0", 100), Delta("ANE0_1", 200), Delta("ANE", 5, "events"), Delta("DRAM", 1_000)],
            joules);

        Assert.Equal(0.3, joules[(PowerComponent.NeuralEngine, PowerRails.NeuralEngine)], precision: 9);
        Assert.Equal(1.0, joules[(PowerComponent.Memory, PowerRails.Dram)], precision: 9);
    }

    private static IOReportChannelSample Delta(string channel, long value, string unit = "mJ") =>
        new(
            "Energy Model",
            string.Empty,
            channel,
            value,
            [],
            unit);

    [Theory]
    [InlineData("ANE",        "ANE",  0)]
    [InlineData("ANE0",       "ANE",  1)]
    [InlineData("DIE_1_ANE",  "ANE",  1)]
    [InlineData("ANE0_1",     "ANE",  2)]
    [InlineData("DIE_0_ANE1", "ANE",  2)]
    [InlineData("DRAM0_0",    "DRAM", 2)]
    public void Rank_Counts_The_Levels_Of_Detail(string channel, string block, int rank)
    {
        Assert.Equal(rank, EnergyChannelFamily.Rank(channel, block));
    }

    [Theory]
    [InlineData("ANE0 SRAM")]
    [InlineData("ANEX")]
    [InlineData("ANE_")]
    [InlineData("DIE_ANE")]
    [InlineData("PACC0_CPU")]
    [InlineData("GPU Energy")]
    public void Rank_Rejects_Other_Channels(string channel)
    {
        Assert.Null(EnergyChannelFamily.Rank(channel, "ANE"));
    }

    [Fact]
    public void Select_Keeps_Every_Channel_At_The_Least_Detailed_Level()
    {
        Assert.Equal(["ANE0"], EnergyChannelFamily.Select([Delta("ANE0_0", 1), Delta("ANE0", 2), Delta("ANE0_1", 3)], "ANE").Select(delta => delta.Name));
        Assert.Equal(["ANE0_0", "ANE0_1"], EnergyChannelFamily.Select([Delta("ANE0_0", 1), Delta("ANE0_1", 3)], "ANE").Select(delta => delta.Name));
        Assert.Empty(EnergyChannelFamily.Select([Delta("DRAM", 1)], "ANE"));
    }
}
#endif
