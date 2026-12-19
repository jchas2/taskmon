#if __APPLE__
using Task.Monitor.System.Services.Power.Providers.MacOS;

namespace Task.Monitor.System.Services.Tests.Power;

public sealed class EnergyModelHealthTests
{
    private const double Interval = 1.5;

    private static EnergyModelState Run(EnergyModelHealth health, double start, params bool[] moves)
    {
        EnergyModelState state = health.State;

        for (int i = 0; i < moves.Length; i++) {
            state = health.Update(start + i * Interval, moves[i], 5);
        }

        return state;
    }

    // An M5 Max on macOS 27 publishes about every 2.1 s, so some samples see no change.
    [Fact]
    public void Update_Reports_Batched_When_Samples_Miss_Publications()
    {
        EnergyModelHealth health = new();

        Assert.Equal(EnergyModelState.Batched, Run(
            health,
            0,
            true,
            false,
            true,
            false,
            true,
            true,
            false,
            true));
    }

    [Fact]
    public void Update_Reports_Frozen_After_Five_Silent_Seconds()
    {
        EnergyModelHealth health = new();

        Assert.Equal(EnergyModelState.Live,   Run(
            health,
            0,
            true,
            false,
            false,
            false));

        Assert.Equal(EnergyModelState.Frozen, health.Update(6.0, false, 0));
    }

    [Fact]
    public void Update_Reports_Frozen_On_A_Catch_Up_Jump()
    {
        EnergyModelHealth health = new();

        Run(
            health,
            0,
            true,
            true);

        Assert.Equal(EnergyModelState.Frozen, health.Update(3.0, true, 5_000));
    }

    [Fact]
    public void Update_Reports_Frozen_When_The_Counter_Never_Moves()
    {
        Assert.Equal(EnergyModelState.Frozen, Run(
            new EnergyModelHealth(),
            0,
            false,
            false,
            false,
            false,
            false));
    }

    [Fact]
    public void Update_Returns_To_Live_After_Ten_Seconds_Of_Regular_Moves()
    {
        EnergyModelHealth health = new();

        Run(
            health,
            0,
            false,
            false,
            false,
            false,
            false);

        Assert.Equal(EnergyModelState.Frozen, Run(
            health,
            7.5,
            true,
            true,
            true,
            true,
            true,
            true));

        Assert.Equal(EnergyModelState.Live,   Run(
            health,
            16.5,
            true,
            true));
    }

    // A frozen counter catches up in a few pieces a second or two apart, then stops again.
    [Fact]
    public void Update_Stays_Frozen_Through_A_Refresh_In_Pieces()
    {
        EnergyModelHealth health = new();

        Run(
            health,
            0,
            false,
            false,
            false,
            false,
            false);

        Assert.Equal(EnergyModelState.Frozen, Run(
            health,
            9.0,
            true,
            true,
            false,
            true,
            false,
            false,
            false,
            false));
    }

    [Fact]
    public void Update_Stays_Live_While_The_Counter_Moves_Every_Sample()
    {
        Assert.Equal(EnergyModelState.Live, Run(
            new EnergyModelHealth(),
            0,
            true,
            true,
            true,
            true,
            true,
            true,
            true,
            true));
    }
}
#endif
