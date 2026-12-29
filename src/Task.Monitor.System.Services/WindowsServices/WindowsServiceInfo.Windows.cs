#if __WIN32__
namespace Task.Monitor.System.Services.WindowsServices;

public sealed class WindowsServiceInfo
{
    public string                  ServiceName      { get; set; } = string.Empty;
    public string                  DisplayName      { get; set; } = string.Empty;
    public string?                 Description      { get; set; }
    public WindowsServiceStatus    Status           { get; set; }
    public WindowsServiceStartType StartType        { get; set; }
    public bool                    DelayedAutoStart { get; set; }
    public string?                 LogOnAs          { get; set; }
    public string?                 ImagePath        { get; set; }
    public int                     ProcessId        { get; set; }

    public bool IsPending => Status
        is WindowsServiceStatus.StartPending
        or WindowsServiceStatus.StopPending
        or WindowsServiceStatus.ContinuePending
        or WindowsServiceStatus.PausePending;
}
#endif
