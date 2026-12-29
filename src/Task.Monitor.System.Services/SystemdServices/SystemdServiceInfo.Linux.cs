#if __LINUX__
namespace Task.Monitor.System.Services.SystemdServices;

public sealed class SystemdServiceInfo
{
    private const string ServiceSuffix = ".service";

    // The unit's ID, such as ssh.service.
    public string               Name           { get; set; } = string.Empty;
    public SystemdScope         Scope          { get; set; }
    public string?              Description    { get; set; }
    public SystemdServiceStatus Status         { get; set; }
    public string               ActiveState    { get; set; } = string.Empty;
    public string               SubState       { get; set; } = string.Empty;
    public SystemdStartType     StartType      { get; set; }
    public string?              UnitFileState  { get; set; }
    public int                  ProcessId      { get; set; }
    public string?              Command        { get; set; }
    public string?              User           { get; set; }
    public string?              Type           { get; set; }
    public string?              UnitPath       { get; set; }
    public int?                 LastExitStatus { get; set; }
    public int?                 LastSignal     { get; set; }

    // Every unit listed is a service, so the list leaves the suffix off.
    public string DisplayName => Name.EndsWith(ServiceSuffix, StringComparison.Ordinal) ? Name[..^ServiceSuffix.Length] : Name;
}
#endif
