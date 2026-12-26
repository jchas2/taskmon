#if __LINUX__
using Task.Monitor.System.Services.Common;

namespace Task.Monitor.System.Services.SystemdServices;

// What the last scans learnt of each manager, so a poll asks systemd only for what has changed.
internal sealed class SystemdScanCache
{
    private readonly ScopeState[] scopes = [new(), new()];

    // A unit's details, and the state it was in when they were read.
    internal sealed record CachedDetails(string Active, string Sub, SystemdServiceLookup.UnitDetails Details);

    internal sealed class ScopeState
    {
        public Dictionary<string, CachedDetails> Details { get; } = new(StringComparer.Ordinal);

        public string? LoadStamp { get; set; }

        public int PollsSinceUnitFiles { get; set; }

        // Each unit file's state, by name.
        public Dictionary<string, string>? UnitFiles { get; set; }
    }

    public ScopeState For(SystemdScope scope) => scopes[(int)scope];

    public TargetUser? TargetUser { get; set; }
}
#endif
