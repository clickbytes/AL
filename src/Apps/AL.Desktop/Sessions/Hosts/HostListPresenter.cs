namespace AL.Desktop;

internal readonly record struct HostIdentity(int Pid, long? StartUtcTicks);
internal enum HostListOperationKind { InitialLoad, Refresh, Open }
internal sealed record HostListOperation(Guid Id, HostListOperationKind Kind, HostIdentity? Target, string Label);
internal sealed record HostListRow(HostEntry Entry, HostIdentity Identity, bool Current, string Action, string Name,
    string Terminals, bool OpenEnabled, string? PendingAction, string? Note);

internal sealed record HostListState(IReadOnlyList<HostEntry> Entries, string Message,
    PresentationPhase Phase = PresentationPhase.Empty, HostListOperation? Operation = null,
    IReadOnlySet<HostIdentity>? LaunchRequested = null, HostIdentity? FailedTarget = null, bool Stale = false,
    string? LaunchFailure = null)
{
    internal bool Busy => Operation is not null;
    internal bool HasRows => Entries.Count > 0;

    internal IEnumerable<HostListRow> Rows(HostIdentity local)
    {
        foreach (var entry in Entries.OrderByDescending(e => e.Identity == local).ThenBy(e => e.Pid))
        {
            var identity = entry.Identity;
            var current = identity == local;
            var launchRequested = LaunchRequested?.Contains(identity) == true;
            var action = current ? "All terminals" : !entry.CanLaunch ? "Unavailable" :
                launchRequested ? "Launch requested" : Stale && HasRows ? "Refresh to retry" :
                FailedTarget is not null ? "Refresh before retry" : "Open host";
            var pending = Operation is { Kind: HostListOperationKind.Open } work && work.Target == identity
                ? work.Label : null;
            yield return new(entry, identity, current, action,
                $"Host {entry.Pid}   ·   {(current ? "This window" : entry.Label)}",
                entry.Shells.Length == 0 ? "No running terminals" : $"Terminal PIDs   {string.Join("  ·  ", entry.Shells)}",
                !Busy && (current || CanOpen(entry)), pending, identity == FailedTarget ? LaunchFailure : null);
        }
    }

    internal bool CanOpen(HostEntry entry) => !Stale && FailedTarget is null && entry.CanLaunch &&
        LaunchRequested?.Contains(entry.Identity) != true;
}

// Each dialog owns one presenter. Its operations resume on the caller's UI context.
internal sealed class HostListPresenter(Func<Task<HostEntry[]>> load, Func<HostEntry, Task> open) : IDisposable
{
    private bool disposed;
    private bool hasLoaded;
    internal HostListState State { get; private set; } = new([], "");
    internal event Action<HostListState>? Changed;

    internal async Task ReloadAsync()
    {
        if (disposed || State.Operation is not null) return;
        var initial = !hasLoaded;
        var operation = new HostListOperation(Guid.NewGuid(), initial ? HostListOperationKind.InitialLoad : HostListOperationKind.Refresh,
            null, initial ? "Checking available hosts…" : "Refreshing hosts…");
        Publish(State with
        {
            Message = operation.Label,
            Phase = initial ? PresentationPhase.Loading : State.Phase,
            Operation = operation,
            FailedTarget = initial ? null : State.FailedTarget
        });
        if (disposed || State.Operation?.Id != operation.Id) return;
        HostEntry[] entries;
        try { entries = await load(); }
        catch (Exception failure)
        {
            if (disposed || State.Operation?.Id != operation.Id) return;
            var message = initial
                ? $"Host list unavailable. {failure.Message} Refresh to retry."
                : State.HasRows ? $"Couldn’t refresh hosts. Showing last results. {failure.Message}"
                    : $"Couldn’t refresh hosts. {failure.Message} Refresh to retry.";
            Publish(State with
            {
                Message = message,
                Phase = initial ? FailurePhase(failure) : State.Phase,
                Operation = null,
                Stale = !initial && State.HasRows
            });
            return;
        }

        if (disposed || State.Operation?.Id != operation.Id) return;
        hasLoaded = true;
        var summary = entries.Length == 0 ? "No hosts found for this Windows login." :
            $"{entries.Length} hosts   ·   {entries.Sum(e => e.Shells.Length)} terminals   ·   Open host requests its matching Desktop.";
        Publish(new(entries, summary, entries.Length == 0 ? PresentationPhase.Empty : PresentationPhase.Ready,
            LaunchRequested: entries.Select(entry => entry.Identity)
                .Where(identity => State.LaunchRequested?.Contains(identity) == true).ToHashSet()));
    }

    internal async Task OpenAsync(HostEntry entry)
    {
        if (disposed || State.Busy || !State.CanOpen(entry) ||
            !State.Entries.Any(e => ReferenceEquals(e, entry))) return;
        var identity = entry.Identity;
        var operation = new HostListOperation(Guid.NewGuid(), HostListOperationKind.Open, identity,
            $"Opening host {entry.Pid}…");
        Publish(State with { Operation = operation, FailedTarget = null });
        if (disposed || State.Operation?.Id != operation.Id) return;
        try { await open(entry); }
        catch (Exception failure)
        {
            if (disposed || State.Operation?.Id != operation.Id) return;
            var message = failure is OperationCanceledException
                ? $"Opening host {entry.Pid} was cancelled. Refresh before retrying."
                : $"The launcher did not confirm host {entry.Pid}. Refresh before retrying. {failure.Message}";
            Publish(State with { Operation = null, FailedTarget = identity, LaunchFailure = message,
                Message = "The host could not be opened. Refresh to retry.",
                Phase = FailurePhase(failure) });
            return;
        }

        if (disposed || State.Operation?.Id != operation.Id) return;
        var requested = new HashSet<HostIdentity>(State.LaunchRequested ?? new HashSet<HostIdentity>()) { identity };
        Publish(State with
        {
            Operation = null,
            LaunchRequested = requested,
            FailedTarget = null,
            Message = $"Launch request sent for host {entry.Pid}. The other Desktop may still be starting.",
            Phase = PresentationPhase.Ready
        });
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
        if (State.Operation is not null) State = State with { Operation = null, Phase = PresentationPhase.Cancelled };
        disposed = true;
        Changed = null;
    }
}
