#if __LINUX__
namespace Task.Monitor.System.Services.SystemdServices;

// A unit file's state, in the words the Windows services pane uses: enabled units start
// automatically, disabled ones can be started by hand, static ones start when another unit or a
// trigger needs them, and masked ones can't be started at all.
public enum SystemdStartType
{
    Automatic,
    Manual,
    OnDemand,
    Disabled,
    Unknown
}
#endif
