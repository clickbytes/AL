using AL.Agents;
using AL.Discovery;

namespace AL.Desktop;

/// <summary>
/// The sign-in checks of the listed profiles, at most two at a time. A result counts only while its profile is
/// listed unchanged and no newer check has replaced it.
/// </summary>
internal sealed class AgentSignInChecks(AgentCatalog catalog,
    Func<IAgentAdapter, CancellationToken, Task<RememberedApproval>>? findExecutable = null,
    Func<IAgentAdapter, AgentAccount, CliApproval, CancellationToken, Task<AgentStatusResult?>>? checkStatus = null)
{
    private const int Parallel = 2;

    /// <summary>Tests give substitutes for the managed settings of the computer.</summary>
    internal static Func<IAgentAdapter, AgentAccount, AgentLoginSettings> ReadSettings { get; set; } =
        (adapter, account) => AgentLoginSettings.Read(adapter, account);

    private sealed class Entry(AgentProfile profile, AgentSignIn state)
    {
        internal AgentProfile Profile { get; } = profile;
        internal CancellationTokenSource Cancellation { get; } = new();
        internal AgentSignIn State { get; set; } = state;
    }

    private readonly Func<IAgentAdapter, CancellationToken, Task<RememberedApproval>> findExecutable =
        findExecutable ?? AgentStatusSources.FindRemembered;
    private readonly Func<IAgentAdapter, AgentAccount, CliApproval, CancellationToken, Task<AgentStatusResult?>> checkStatus =
        checkStatus ?? AgentStatusSources.CheckStatus;
    private readonly Dictionary<Guid, Entry> entries = [];
    private readonly SemaphoreSlim slots = new(Parallel);
    private readonly Lock gate = new();
    private int running;

    internal event Action<Guid>? Changed;

    /// <summary>
    /// No check runs or waits. A replaced or cancelled check counts until it has ended: it can still be reading the
    /// program.
    /// </summary>
    internal bool Idle => Volatile.Read(ref running) == 0;

    internal AgentSignIn Of(Guid profileId)
    {
        lock (gate)
            return entries.TryGetValue(profileId, out var entry) ? entry.State : new(AgentSignInState.Unknown, false);
    }

    /// <summary>Forgets profiles that are gone and checks new or changed ones, or all of them.</summary>
    internal void Refresh(IReadOnlyList<AgentAccountRow> rows, bool all)
    {
        AgentAccountRow[] due;
        lock (gate)
        {
            foreach (var id in entries.Keys.Except(rows.Select(row => row.Profile.Id)).ToArray()) Drop(id);
            due = rows.Where(row => all || !entries.TryGetValue(row.Profile.Id, out var entry) ||
                entry.Profile != row.Profile).ToArray();
        }
        foreach (var row in due) Check(row);
    }

    internal void Check(AgentAccountRow row)
    {
        var entry = Replace(row, new(AgentSignInState.Unknown, Checking: true));
        Interlocked.Increment(ref running);
        _ = RunAsync(entry, row);
    }

    /// <summary>A sign-in can change the stored login at any time from now on, so nothing is claimed.</summary>
    internal void SignInStarted(AgentAccountRow row) =>
        Replace(row, new(AgentSignInState.Unknown, false, AgentSignInNote.SignInStarted, Settings: Of(row.Profile.Id).Settings));

    internal void Cancel()
    {
        lock (gate)
            foreach (var id in entries.Keys.ToArray()) Drop(id);
    }

    private Entry Replace(AgentAccountRow row, AgentSignIn state)
    {
        var entry = new Entry(row.Profile, state);
        lock (gate)
        {
            Drop(row.Profile.Id);
            entries.Add(row.Profile.Id, entry);
        }
        Changed?.Invoke(row.Profile.Id);
        return entry;
    }

    private void Drop(Guid id)
    {
        if (entries.Remove(id, out var entry)) entry.Cancellation.Cancel();
    }

    private async Task RunAsync(Entry entry, AgentAccountRow row)
    {
        var cancellation = entry.Cancellation.Token;
        AgentLoginSettings? settings = null;
        try
        {
            if (row.State != AgentAccountState.Ready || catalog.Find(row.Profile.AdapterId) is not { } adapter)
            {
                Publish(entry, new(AgentSignInState.Unknown, false, row.State == AgentAccountState.FolderMissing
                    ? AgentSignInNote.FolderUnavailable : AgentSignInNote.Unsupported));
                return;
            }
            var account = row.Profile.Account;
            // The warning does not wait for a free slot or for an approved CLI.
            settings = await Task.Run(() => ReadSettings(adapter, account), cancellation);
            Publish(entry, new(AgentSignInState.Unknown, Checking: true, Settings: settings));
            await slots.WaitAsync(cancellation);
            try
            {
                cancellation.ThrowIfCancellationRequested();
                var (approval, changed) = await findExecutable(adapter, cancellation);
                if (approval is null)
                {
                    Publish(entry, new(AgentSignInState.Unknown, false,
                        changed ? AgentSignInNote.ApprovalChanged : AgentSignInNote.NotApproved, Settings: settings));
                    return;
                }
                var result = await checkStatus(adapter, account, approval, cancellation);
                Publish(entry, result is null
                    ? new(AgentSignInState.Unknown, false, AgentSignInNote.ApprovalChanged, Settings: settings)
                    : new(result.State, false, Failure: result.Failure, Settings: settings));
            }
            finally { slots.Release(); }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        // Whatever went wrong, the state is unknown. The failure may quote the CLI, so it is not shown.
        catch (Exception) { Publish(entry, new(AgentSignInState.Unknown, false, AgentSignInNote.Failed, Settings: settings)); }
        finally { Interlocked.Decrement(ref running); }
    }

    private void Publish(Entry entry, AgentSignIn state)
    {
        lock (gate)
        {
            if (!entries.TryGetValue(entry.Profile.Id, out var current) || current != entry) return;
            entry.State = state;
        }
        Changed?.Invoke(entry.Profile.Id);
    }
}
