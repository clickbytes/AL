using AL.Agents;
using AL.Discovery;

namespace AL.Desktop;

internal enum AgentAccountState { Ready, FolderMissing, UnknownAgent }

internal sealed record AgentAccountRow(AgentProfile Profile, string AgentName, string Folder, AgentAccountState State)
{
    internal static AgentAccountRow Of(AgentProfile profile, AgentCatalog catalog)
    {
        var adapter = catalog.Find(profile.AdapterId);
        var folder = (profile.Account as ConfigDirectoryAccount)?.Directory ?? "";
        var state = adapter is null ? AgentAccountState.UnknownAgent
            : AgentProfileDirectory.IsAvailable(folder) ? AgentAccountState.Ready : AgentAccountState.FolderMissing;
        return new(profile, adapter?.DisplayName ?? profile.AdapterId, folder, state);
    }
}

/// <summary>The first account of an agent is its default one.</summary>
internal readonly record struct AgentAccountOrder(int Index, int Count)
{
    internal bool IsDefault => Index == 0;
    internal bool IsLast => Index >= Count - 1;
}

internal sealed record AgentActionOutcome(Guid ProfileId, string? Error = null)
{
    internal bool Succeeded => Error is null;
}

/// <summary>
/// The state of the accounts page. Every change is saved at once. Closing or reloading the page makes the
/// results of earlier calls stale: they are not shown, and an action then returns null.
/// </summary>
internal sealed class AgentAccountsPresenter
{
    private readonly AgentAccountStore store;
    private readonly Func<AgentCatalog, IReadOnlyList<AgentProfile>, AgentDiscovery> search;
    private int generation;
    private Task loading = Task.CompletedTask;
    private bool open;
    private bool shown = true;

    internal AgentAccountsPresenter(AgentAccountStore store, AgentCatalog? catalog = null,
        Func<IAgentAdapter, CancellationToken, Task<RememberedApproval>>? findExecutable = null,
        Func<IAgentAdapter, AgentAccount, CliApproval, CancellationToken, Task<AgentStatusResult?>>? checkStatus = null,
        Func<AgentCatalog, IReadOnlyList<AgentProfile>, AgentDiscovery>? search = null,
        AgentSignInStates? states = null)
    {
        this.store = store;
        this.search = search ?? AgentDiscovery.Search;
        Catalog = catalog ?? AgentCatalog.BuiltIn;
        SignIns = states?.Checks ?? new(Catalog, findExecutable, checkStatus);
    }

    internal AgentCatalog Catalog { get; }
    internal AgentSignInChecks SignIns { get; }
    /// <summary>
    /// False while the loaded page cannot be seen, so that no CLI runs for it. The page reloads when it is shown
    /// again.
    /// </summary>
    internal bool Shown
    {
        get => shown;
        set
        {
            shown = value;
            if (!value) SignIns.Cancel();
        }
    }
    internal IReadOnlyList<AgentAccountRow> Rows { get; private set; } = [];
    /// <summary>Accounts without a profile and installed CLIs, as of the last load of a visible page.</summary>
    internal AgentDiscovery Discovery { get; private set; } = AgentDiscovery.Nothing;
    /// <summary>Why the profile file cannot be used. Actions are refused while this is set.</summary>
    internal string? Problem { get; private set; }
    internal bool IsLoaded { get; private set; }
    internal bool IsBusy { get; private set; }
    internal bool CanAct => Problem is null && !IsBusy;
    // Settings keeps a closed page and its rows. Nothing is read or checked for one that nobody sees.
    private bool Watched => open && Shown;

    internal event Action? Changed;
    /// <summary>The saved profiles changed, also when the page that changed them is already closed.</summary>
    internal event Action? ProfilesChanged;

    internal void Close()
    {
        generation++;
        open = false;
        SignIns.Cancel();
    }

    internal Task LoadAsync() => LoadAsync(announce: true);

    private Task LoadAsync(bool announce) => loading = ReadAsync(announce);

    private async Task ReadAsync(bool announce)
    {
        open = true;
        var ticket = ++generation;
        AgentAccountRow[] rows;
        AgentDiscovery found;
        var visible = Shown;
        try
        {
            (rows, found) = await store.RunAsync(profiles =>
            {
                var known = profiles.List();
                return (known.Select(profile => AgentAccountRow.Of(profile, Catalog)).ToArray(), visible ? Search(known) : AgentDiscovery.Nothing);
            });
        }
        catch (Exception failure) when (AgentFailureText.Handles(failure))
        {
            if (ticket != generation) return;
            Rows = [];
            Discovery = AgentDiscovery.Nothing;
            Problem = AgentFailureText.Describe(failure);
            IsLoaded = true;
            SignIns.Cancel();
            Changed?.Invoke();
            return;
        }
        if (ticket != generation) return;
        var differs = IsLoaded && Problem is null && !Rows.Select(row => row.Profile).SequenceEqual(rows.Select(row => row.Profile));
        Rows = rows;
        Discovery = found;
        Problem = null;
        IsLoaded = true;
        // An opened or reloaded page checks every account; after an action only new or changed ones.
        if (Shown) SignIns.Refresh(rows, all: announce);
        Changed?.Invoke();
        if (announce && differs) ProfilesChanged?.Invoke();
    }

    internal Task<AgentActionOutcome?> AttachAsync(string name, string adapterId, string directory) =>
        ActAsync(Guid.Empty, profiles => profiles.Attach(name, adapterId, directory).Id);

    internal Task<AgentActionOutcome?> CreateAsync(string name, string adapterId, string parent)
    {
        if (!NewAccountFolder.TryBuild(parent, name, out var directory, out var error))
            return Task.FromResult<AgentActionOutcome?>(new(Guid.Empty, error));
        return ActAsync(Guid.Empty, profiles => profiles.CreateNew(name, adapterId, directory).Id);
    }

    internal Task<AgentActionOutcome?> RenameAsync(AgentProfile expected, string name) =>
        ActAsync(expected.Id, profiles => profiles.Rename(expected, name).Id);

    // A profile that another window already removed counts as removed.
    internal Task<AgentActionOutcome?> RemoveAsync(AgentProfile expected) =>
        ActAsync(expected.Id, profiles => { profiles.Remove(expected); return expected.Id; });

    /// <inheritdoc cref="AgentProfileStore.Move"/>
    internal Task<AgentActionOutcome?> MoveAsync(AgentProfile expected, int offsetWithinAgent) =>
        ActAsync(expected.Id, profiles => { profiles.Move(expected, offsetWithinAgent); return expected.Id; });

    /// <summary>
    /// Makes the account the first of its agent, however far back the saved order has it by now: another window may
    /// have moved it since this page read the list.
    /// </summary>
    internal Task<AgentActionOutcome?> MakeDefaultAsync(AgentProfile expected) => MoveAsync(expected, int.MinValue);

    /// <summary>The place of a listed account among those of its agent.</summary>
    internal AgentAccountOrder OrderOf(AgentProfile profile)
    {
        var group = Rows.Where(row => row.Profile.AdapterId == profile.AdapterId).Select(row => row.Profile.Id).ToList();
        return new(Math.Max(0, group.IndexOf(profile.Id)), group.Count);
    }

    /// <summary>Checks every account of the agent again, after its program was approved.</summary>
    internal void CheckAgain(string adapterId)
    {
        if (!Watched) return;
        foreach (var row in Rows.Where(row => row.Profile.AdapterId == adapterId)) SignIns.Check(row);
    }

    /// <summary>
    /// Checks the accounts that waited for a program which another page has approved meanwhile. A running check is
    /// replaced too: it can have looked for the approval before there was one.
    /// </summary>
    internal void CheckApproved(string adapterId)
    {
        if (!Watched) return;
        foreach (var row in Rows.Where(row => row.Profile.AdapterId == adapterId && SignIns.Of(row.Profile.Id) is
            { Checking: true } or { Note: AgentSignInNote.NotApproved or AgentSignInNote.ApprovalChanged }))
            SignIns.Check(row);
    }

    /// <summary>
    /// Reads the accounts again after they changed elsewhere. Only new and changed accounts are checked. A running
    /// load or action shows its own result first.
    /// </summary>
    internal async Task RefreshAsync()
    {
        await loading;
        if (!Watched || !IsLoaded || Problem is not null || IsBusy) return;
        var ticket = generation;
        AgentAccountRow[] rows;
        try { rows = await store.RunAsync(profiles => profiles.List().Select(profile => AgentAccountRow.Of(profile, Catalog)).ToArray()); }
        // A reload or the next action says what is wrong with the file.
        catch (Exception failure) when (AgentFailureText.Handles(failure)) { return; }
        if (ticket != generation || IsBusy || !Watched || rows.SequenceEqual(Rows)) return;
        Rows = rows;
        Discovery = Discovery with { Accounts = [.. Discovery.Accounts.Where(found => !rows.Any(row => IsAccountOf(row, found)))] };
        SignIns.Refresh(rows, all: false);
        Changed?.Invoke();
    }

    private static bool IsAccountOf(AgentAccountRow row, FoundAgentAccount found) =>
        row.Profile.AdapterId == found.AdapterId && string.Equals(row.Folder,
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(found.Directory)), StringComparison.OrdinalIgnoreCase);

    private async Task<AgentActionOutcome?> ActAsync(Guid subject, Func<AgentProfileStore, Guid> work)
    {
        if (!CanAct) return null;
        var ticket = generation;
        IsBusy = true;
        Changed?.Invoke();
        Guid id;
        try { id = await store.RunAsync(work); }
        catch (Exception failure) when (AgentFailureText.Handles(failure))
        {
            IsBusy = false;
            var message = AgentFailureText.Describe(failure);
            var current = ticket == generation;
            if (current && failure is InvalidDataException or NotSupportedException) Problem = message;
            Changed?.Invoke();
            return current ? new(subject, message) : null;
        }
        catch
        {
            IsBusy = false;
            Changed?.Invoke();
            throw;
        }
        IsBusy = false;
        var stale = ticket != generation;
        ProfilesChanged?.Invoke();
        // A page that was reloaded while the action ran may still show the earlier list.
        if (open) await LoadAsync(announce: false);
        else Changed?.Invoke();
        return stale ? null : new(id);
    }

    // The saved accounts stay usable when a folder or PATH cannot be searched.
    private AgentDiscovery Search(IReadOnlyList<AgentProfile> known)
    {
        try { return search(Catalog, known); }
        catch (Exception failure) when (AgentFailureText.Handles(failure)) { return AgentDiscovery.Nothing; }
    }
}
