using SysThreading = System.Threading;

namespace Task.Monitor.System.Services.Tests;

internal sealed class SnapshotRecorder : IDisposable
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    private readonly ServiceController    controller;
    private readonly List<SystemSnapshot> snapshots = [];
    private readonly object               gate      = new();

    public SnapshotRecorder(ServiceController controller)
    {
        this.controller                   = controller;
        controller.SystemSnapshotUpdated += OnSystemSnapshotUpdated;
    }

    public void Dispose() => controller.SystemSnapshotUpdated -= OnSystemSnapshotUpdated;

    private void OnSystemSnapshotUpdated(object? sender, SystemSnapshotEventArgs e)
    {
        lock (gate) {
            snapshots.Add(e.Snapshot);
            SysThreading::Monitor.PulseAll(gate);
        }
    }

    public SystemSnapshot? WaitFor(Func<SystemSnapshot, bool> predicate) =>
        WaitUntil(published => published.FirstOrDefault(predicate));

    public SystemSnapshot? WaitForUpdates<T>(Func<SystemSnapshot, T?> selector, int count) where T : class =>
        WaitUntil(published => {
            HashSet<T> seen = new(ReferenceEqualityComparer.Instance);

            foreach (SystemSnapshot snapshot in published) {
                if (selector(snapshot) is { } value && seen.Add(value) && seen.Count == count) {
                    return snapshot;
                }
            }

            return null;
        });

    private SystemSnapshot? WaitUntil(Func<List<SystemSnapshot>, SystemSnapshot?> find)
    {
        DateTime deadline = DateTime.UtcNow + Timeout;

        lock (gate) {
            while (true) {
                if (find(snapshots) is { } found) {
                    return found;
                }

                TimeSpan remaining = deadline - DateTime.UtcNow;

                if (remaining <= TimeSpan.Zero || !SysThreading::Monitor.Wait(gate, remaining)) {
                    return find(snapshots) ?? snapshots.LastOrDefault();
                }
            }
        }
    }
}
