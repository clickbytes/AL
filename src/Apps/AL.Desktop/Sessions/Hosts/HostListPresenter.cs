namespace AL.Desktop;

internal sealed record HostListRow(HostEntry Entry, bool Current, string Action, string Name, string Terminals);

internal sealed record HostListState(IReadOnlyList<HostEntry> Entries, string Message, PresentationPhase Phase = PresentationPhase.Empty,
    bool Opened = false)
{
    internal bool Busy => Phase == PresentationPhase.Loading || Opened;

    internal IEnumerable<HostListRow> Rows(int processId)
    {
        foreach (var entry in Entries.OrderByDescending(e => e.Pid == processId).ThenBy(e => e.Pid))
        {
            var current = entry.Pid == processId;
            yield return new(entry, current, current ? "All terminals" : entry.CanOpen ? "Open host" : "Unavailable",
                $"Host {entry.Pid}   ·   {(current ? "This window" : entry.Label)}",
                entry.Shells.Length == 0 ? "No running terminals" : $"Terminal PIDs   {string.Join("  ·  ", entry.Shells)}");
        }
    }
}

// Each dialog owns one presenter. Its operations resume on the caller's UI context.
internal sealed class HostListPresenter(Func<Task<HostEntry[]>> load, Func<HostEntry, Task> open) : IDisposable
{
    private bool disposed;
    internal HostListState State { get; private set; } = new([], "");
    internal event Action<HostListState>? Changed;

    internal async Task ReloadAsync()
    {
        if (disposed || State.Busy) return;
        Publish(new([], "Checking available hosts…", PresentationPhase.Loading));
        HostEntry[] entries;
        try { entries = await load(); }
        catch (Exception failure)
        {
            Publish(new([], "Host list unavailable. " + failure.Message, FailurePhase(failure)));
            return;
        }

        if (disposed) return;
        var summary = entries.Length == 0 ? "No hosts found for this Windows login." :
            $"{entries.Length} hosts   ·   {entries.Sum(e => e.Shells.Length)} terminals   ·   Open host launches its matching Desktop.";
        Publish(new(entries, summary, entries.Length == 0 ? PresentationPhase.Empty : PresentationPhase.Ready));
    }

    internal async Task OpenAsync(HostEntry entry)
    {
        if (disposed || State.Busy || !entry.CanOpen || !State.Entries.Any(e => ReferenceEquals(e, entry))) return;
        Publish(State with { Phase = PresentationPhase.Loading, Message = $"Checking host {entry.Pid}…" });
        try { await open(entry); }
        catch (Exception failure)
        {
            Publish(State with { Phase = FailurePhase(failure), Message = "Host could not be opened. Refresh and retry. " + failure.Message });
            return;
        }
        Publish(State with { Phase = PresentationPhase.Ready, Opened = true });
    }

    private static PresentationPhase FailurePhase(Exception failure) =>
        failure is OperationCanceledException ? PresentationPhase.Cancelled : PresentationPhase.Error;

    private void Publish(HostListState state)
    {
        if (disposed) return;
        State = state;
        Changed?.Invoke(state);
    }

    public void Dispose()
    {
        if (State.Phase == PresentationPhase.Loading) State = State with { Phase = PresentationPhase.Cancelled };
        disposed = true;
        Changed = null;
    }
}
