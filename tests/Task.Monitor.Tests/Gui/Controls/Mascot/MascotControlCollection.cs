namespace Task.Monitor.Tests.Gui.Controls.Mascot;

// Play_Animates_On_A_Timer needs its timer ticks and draws on time. Tests running alongside it can switch off
// Control.RedrawEnabled, hold DrawingLock or tie up the thread pool for seconds on a slow CI runner.
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class MascotControlCollection
{
    public const string Name = "MascotControl";
}
