using Task.Monitor.System.Services.Power;

namespace Task.Monitor.System.Services.Tests.Power;

public sealed class PowerReadingArbiterTests
{
    private static readonly PowerSource[] Priority = [PowerSource.Clpc, PowerSource.IOReport, PowerSource.PmpEnergy];

    private static PowerReading Reading(
        PowerComponent component,
        string         rail,
        PowerSource    source,
        double         watts,
        string         componentId = "") =>
        new() { Component = component, ComponentId = componentId, Rail = rail, Source = source, Watts = watts };

    [Fact]
    public void Select_Keeps_Readings_Of_Different_Rails_And_Components()
    {
        PowerReadingArbiter arbiter = new(nameof(PowerReadingArbiterTests), Priority);

        List<PowerReading> selected = arbiter.Select([
            Reading(
                PowerComponent.Gpu,
                PowerRails.Gpu,
                PowerSource.IOReport,
                1,
                "0"),
            Reading(
                PowerComponent.Gpu,
                PowerRails.Gpu,
                PowerSource.IOReport,
                2,
                "1"),
            Reading(
                PowerComponent.Cpu,
                PowerRails.Cpu,
                PowerSource.IOReport,
                3),
            Reading(
                PowerComponent.Cpu,
                PowerRails.EfficiencyCores,
                PowerSource.IOReport,
                4),
        ]);

        Assert.Equal([1.0, 2.0, 3.0, 4.0], selected.Select(reading => reading.Watts));
    }

    [Fact]
    public void Select_Keeps_The_Highest_Priority_Reading_Where_The_Rail_First_Appeared()
    {
        PowerReadingArbiter arbiter = new(nameof(PowerReadingArbiterTests), Priority);

        List<PowerReading> selected = arbiter.Select([
            Reading(
                PowerComponent.NeuralEngine,
                PowerRails.NeuralEngine,
                PowerSource.PmpEnergy,
                1),
            Reading(
                PowerComponent.Cpu,
                PowerRails.Cpu,
                PowerSource.IOReport,
                5),
            Reading(
                PowerComponent.NeuralEngine,
                PowerRails.NeuralEngine,
                PowerSource.Clpc,
                2),
            Reading(
                PowerComponent.NeuralEngine,
                PowerRails.NeuralEngine,
                PowerSource.IOReport,
                3),
        ]);

        Assert.Equal(2, selected.Count);
        Assert.Equal(PowerSource.Clpc, selected[0].Source);
        Assert.Equal(2, selected[0].Watts);
        Assert.Equal(PowerComponent.Cpu, selected[1].Component);
    }

    [Fact]
    public void Select_Ranks_An_Unlisted_Source_Last()
    {
        PowerReadingArbiter arbiter = new(nameof(PowerReadingArbiterTests), Priority);

        List<PowerReading> selected = arbiter.Select([
            Reading(
                PowerComponent.Memory,
                PowerRails.Dram,
                PowerSource.Smc,
                1),
            Reading(
                PowerComponent.Memory,
                PowerRails.Dram,
                PowerSource.PmpEnergy,
                2),
        ]);

        Assert.Equal(PowerSource.PmpEnergy, Assert.Single(selected).Source);
    }
}
