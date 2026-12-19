#if __APPLE__
namespace Task.Monitor.System.Services.Power.Providers.MacOS;

// macOS 27 only updates the Energy Model counters for entitled samplers. Others see them live, in
// batches every couple of seconds, or frozen for minutes and then caught up in one jump. The CPU
// counter always moves while it is live, since the CPU never draws nothing.
internal sealed class EnergyModelHealth
{
    private const double CatchUpWatts        = 1000;
    private const double FrozenAfterSeconds  = 5;
    private const double RecoverAfterSeconds = 10;

    private double? firstUpdate;
    private double? lastMove;
    private double? runStart;
    private bool    skipped;

    public EnergyModelState State { get; private set; } = EnergyModelState.Live;

    public EnergyModelState Update(double now, bool moved, double impliedCpuWatts)
    {
        firstUpdate ??= now;

        double sinceMove = now - (lastMove ?? firstUpdate.Value);

        if (!moved) {
            skipped = true;

            if (sinceMove >= FrozenAfterSeconds) {
                State    = EnergyModelState.Frozen;
                runStart = null;
            }

            return State;
        }

        lastMove = now;

        if (impliedCpuWatts > CatchUpWatts) {
            State    = EnergyModelState.Frozen;
            runStart = null;
            return State;
        }

        if (runStart is null || sinceMove >= FrozenAfterSeconds) {
            runStart = now;
            skipped  = false;
        }

        if (State != EnergyModelState.Frozen || now - runStart >= RecoverAfterSeconds) {
            State = skipped 
                ? EnergyModelState.Batched 
                : EnergyModelState.Live;
        }

        return State;
    }
}
#endif
