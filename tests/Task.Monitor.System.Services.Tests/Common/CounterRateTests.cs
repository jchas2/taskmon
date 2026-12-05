using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.Tests.Common;

public sealed class CounterRateTests
{
    [Fact]
    public void Accumulate_Adds_The_Increase_To_The_Total_And_Moves_Previous_On()
    {
        long   previous = 1000;
        ulong  total    = 50;

        double rate     = CounterRate.Accumulate(
            current: 3000L,
            ref previous,
            ref total,
            elapsedSeconds: 2.0);

        Assert.Equal(1000.0, rate);
        Assert.Equal(2050UL, total);
        Assert.Equal(3000L, previous);
    }

    [Fact]
    public void Accumulate_Ignores_A_Counter_That_Went_Backwards()
    {
        long   previous = 5000;
        ulong  total    = 50;

        double rate     = CounterRate.Accumulate(
            current: 100L,
            ref previous,
            ref total,
            elapsedSeconds: 1.0);

        Assert.Equal(0.0, rate);
        Assert.Equal(50UL, total);
        Assert.Equal(100L, previous);
    }

    [Fact]
    public void Delta_Clamps_Instead_Of_Wrapping_Unsigned()
    {
        Assert.Equal(512UL, CounterRate.Delta(current: 1536, previous: 1024));
        Assert.Equal(0UL, CounterRate.Delta(current: 1024, previous: 1536));
    }

    [Fact]
    public void PerSecond_Divides_By_The_Elapsed_Interval()
    {
        Assert.Equal(2048.0, CounterRate.PerSecond(1024, elapsedSeconds: 0.5));
    }

    [Fact]
    public void PerSecond_Returns_Zero_On_A_Zero_Interval()
    {
        double result = CounterRate.PerSecond(1024, elapsedSeconds: 0.0);

        Assert.Equal(0.0, result);
        Assert.False(double.IsInfinity(result));
    }
}
