#if __APPLE__
using Task.Monitor.System.Services.Power;
using Task.Monitor.System.Services.Power.Providers.MacOS;

namespace Task.Monitor.System.Services.Tests.Power;

public sealed class EnergyCounterTrackerTests
{
    private static readonly (PowerComponent, string) Ane = (PowerComponent.NeuralEngine, PowerRails.NeuralEngine);

    [Fact]
    public void Add_Divides_Each_Publication_By_Its_Interval()
    {
        EnergyCounterTracker tracker = new();

        Assert.Equal(2.0, tracker.Add(new Dictionary<(PowerComponent, string), double> { [Ane] = 3 }, 1.5, published: true)[Ane]);
        Assert.Equal(4.0, tracker.Add(new Dictionary<(PowerComponent, string), double> { [Ane] = 6 }, 1.5, published: true)[Ane]);
    }

    [Fact]
    public void Add_Holds_The_Last_Reading_And_Spreads_A_Batch_Over_Its_Span()
    {
        EnergyCounterTracker tracker = new();

        tracker.Add(new Dictionary<(PowerComponent, string), double> { [Ane] = 3 }, 1.5, published: true);

        Assert.Equal(2.0, tracker.Add(new Dictionary<(PowerComponent, string), double> { [Ane] = 0 }, 1.5, published: false)[Ane]);
        Assert.Equal(2.0, tracker.Add(new Dictionary<(PowerComponent, string), double> { [Ane] = 6 }, 1.5, published: true)[Ane]);
    }

    [Fact]
    public void Add_Is_Empty_Before_The_First_Publication()
    {
        Assert.Empty(new EnergyCounterTracker().Add(new Dictionary<(PowerComponent, string), double> { [Ane] = 0 }, 1.5, published: false));
    }
}
#endif
