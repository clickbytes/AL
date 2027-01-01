using AL.Memory;
using Avalonia.Threading;

namespace AL.Desktop;

/// <summary>One UI-thread coordinator and background writer for every open window.</summary>
internal sealed class AssistantService : IAskSources, IActivityMemory, IVoiceSettings
{
    internal event Action? VoiceReset;
    private readonly AgentStates agentStates;
    private readonly WorkspaceStores stores;
    private readonly Dictionary<object, Func<IEnumerable<PaneObservation>>> windows = [];
    // Made on the thread of the interface, at first use: background work can be the first to ask for the set.
    private readonly HashSet<object> speechWindows = [];
    private DispatcherTimer? timer;
    private readonly SemaphoreSlim operations = new(1, 1);
    private readonly HashSet<(Guid Project, string Key)> known = [];
    private ActivityStore? store;
    private DateTimeOffset nextImport;
    private bool pending;
    private bool ready;
    private CancellationTokenSource? collecting;
    public SharingConsent Consent { get; } = new();
    public AssistantOptions Options { get; private set; } = AssistantOptions.Empty;
    public AssistantVoiceOptions Voice { get; private set; } = new() { ListenOnOpen = false };
    /// <summary>The saved project selection exists but cannot be used. The memory itself is untouched.</summary>
    internal bool SettingsUnreadable { get; private set; }
    private static string MemoryFile => Path.Combine(AssistantOptions.Root, "memory.db");
    internal ActivityStore Store => ready && store is not null ? store :
        throw new InvalidOperationException("Set up memory first.");
    internal bool Ready => ready;
    internal Task Closed { get; private set; } = Task.CompletedTask;
    internal event Action? Changed;
    internal event Action? ScopeChanged;
    public string Coverage { get; private set; } = "";
    public DateTimeOffset? LastCompleteImport { get; private set; }
    public ActivityItem[] Waiting { get; private set; } = [];
    internal AssistantSuggestions Suggestions { get; } = new();
    public int Revision { get; private set; }

    internal AssistantService(AgentStates agentStates, WorkspaceStores stores)
    {
        this.agentStates = agentStates;
        this.stores = stores;
    }

    private DispatcherTimer NewTimer()
    {
        var created = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        created.Tick += (_, _) => Request();
        return created;
    }

    /// <summary>Follows the agent states while its set runs. Memory opens with the first window, not here.</summary>
    internal void Start()
    {
        agentStates.Changed -= Request;
        agentStates.Changed += Request;
    }

    /// <summary>Ends the service with its set, as if every window had closed. Done when the memory is closed.</summary>
    internal Task EndAsync()
    {
        agentStates.Changed -= Request;
        windows.Clear();
        speechWindows.Clear();
        Close();
        return Closed;
    }

    internal void Register(object window, Func<IEnumerable<PaneObservation>> capture)
    {
        windows[window] = capture;
        if (windows.Count == 1) _ = InitializeAsync();
    }

    internal void Release(object window)
    {
        windows.Remove(window);
        if (windows.Count == 0) Close();
    }

    // STT in the terminal needs the device preferences, even with no project observers.
    internal async Task SetSpeechOnlyAsync(object window, bool enabled)
    {
        if (enabled) speechWindows.Add(window);
        else speechWindows.Remove(window);
        await operations.WaitAsync();
        try
        {
            if (windows.Count != 0) return;
            if (speechWindows.Count == 0) ClearVoice();
            else if (enabled) Voice = await Task.Run(AssistantVoiceOptions.Load);
        }
        finally { operations.Release(); }
    }

    private void ClearVoice()
    {
        Voice = new() { ListenOnOpen = false };
        VoiceReset?.Invoke();
    }

    private void Close()
    {
        timer?.Stop();
        collecting?.Cancel();
        Consent.Expire();
        Suggestions.Clear();
        Closed = ShutdownAsync();
    }

    private async Task ShutdownAsync()
    {
        await operations.WaitAsync();
        try
        {
            if (windows.Count != 0) return;
            ready = false;
            Options = AssistantOptions.Empty;
            if (speechWindows.Count == 0) ClearVoice();
            SettingsUnreadable = false;
            Waiting = [];
            Coverage = "";
            LastCompleteImport = null;
            known.Clear();
            if (store is { } current)
            {
                store = null;
                await current.DisposeAsync();
            }
        }
        catch (Exception e) when (AssistantOptions.Expected(e)) { Coverage = "Memory could not close cleanly."; }
        finally { operations.Release(); }
    }

    private async Task InitializeAsync()
    {
        await operations.WaitAsync();
        try
        {
            if (windows.Count == 0) return;
            Voice = await Task.Run(AssistantVoiceOptions.Load);
            SettingsUnreadable = true;
            var settings = await Task.Run(AssistantOptions.Load);
            SettingsUnreadable = false;
            await ApplyAsync(await VerifyProjectsAsync(settings), []);
        }
        catch (Exception e) when (AssistantOptions.Expected(e))
        {
            Coverage = "Could not open memory. Check AL Assistant settings.";
            Changed?.Invoke();
        }
        finally { operations.Release(); }
        Request();
    }

    private async Task<AssistantOptions> VerifyProjectsAsync(AssistantOptions options)
    {
        if (options.Projects.Length == 0) return options;
        var catalog = await Task.Run(() => stores.Projects().Load());
        var current = options.Projects.Where(p => catalog.Projects.Any(entry => entry.Id == p.Id)).ToArray();
        if (current.Length == options.Projects.Length) return options;
        var reduced = options with { Projects = current };
        // A missing or empty catalog can also be a damaged or moved file. The selection on disk then stays for the next start.
        if (catalog.Projects.Count > 0) await Task.Run(reduced.Save);
        return reduced;
    }

    /// <summary>Saves the selection. Only the projects in <paramref name="forget"/> lose their memory.</summary>
    internal async Task<bool> SaveAsync(AssistantOptions options, AssistantOptions expected, IReadOnlyCollection<Guid> forget)
    {
        collecting?.Cancel();
        await operations.WaitAsync();
        try
        {
            if (windows.Count == 0 || !ReferenceEquals(Options, expected)) return false;
            var verified = await VerifyProjectsAsync(options);
            if (ReferenceEquals(options, verified)) await Task.Run(options.Save);
            SettingsUnreadable = false;
            await ApplyAsync(verified, forget);
        }
        finally { operations.Release(); }
        Request();
        return true;
    }

    internal async Task<bool> SaveVoiceAsync(AssistantVoiceOptions voice, AssistantVoiceOptions expected)
    {
        await operations.WaitAsync();
        try
        {
            if (Voice != expected || windows.Count == 0 && speechWindows.Count == 0) return false;
            if (voice == expected) return true;
            await Task.Run(voice.Save);
            Consent.VoiceChanged(expected, voice);
            Voice = voice;
            VoiceReset?.Invoke();
            Changed?.Invoke();
            return true;
        }
        finally { operations.Release(); }
    }

    /// <summary>Saved decisions of a selected project. Null when there is memory that cannot be counted now.</summary>
    internal async Task<long?> CountDecisionsAsync(Guid project)
    {
        if (!File.Exists(MemoryFile)) return 0;
        if (!ready || !Options.Ids.Contains(project)) return null;
        var page = await Store.QueryAsync(new([project], DateTimeOffset.MinValue, DateTimeOffset.MaxValue,
            Decisions: true, Limit: 1), CancellationToken.None);
        return page.Summary.Sum(summary => summary.Count);
    }

    /// <summary>For a project that the user has deleted.</summary>
    internal async Task ForgetProjectAsync(Guid project)
    {
        collecting?.Cancel();
        await operations.WaitAsync();
        try
        {
            if (Options.Ids.Contains(project))
            {
                var reduced = Options with { Projects = Options.Projects.Where(p => p.Id != project).ToArray() };
                await Task.Run(reduced.Save);
                await ApplyAsync(reduced, [project]);
            }
            else if (SavedStore() is { } saved) await saved.ForgetAsync([project], CancellationToken.None);
        }
        finally { operations.Release(); }
        Request();
    }

    private ActivityStore? SavedStore() => store ??= File.Exists(MemoryFile) ? new ActivityStore(MemoryFile) : null;

    private async Task ApplyAsync(AssistantOptions options, IReadOnlyCollection<Guid> forget)
    {
        timer?.Stop();
        ready = false;
        Consent.Expire();
        Options = options;
        known.Clear();
        Waiting = [];
        Invalidate();
        if (options.Projects.Length > 0 || store is not null || forget.Count > 0)
        {
            store ??= new ActivityStore(MemoryFile);
            if (forget.Count > 0) await store.ForgetAsync(forget, CancellationToken.None);
            await store.SetScopeAsync(options.Ids, options.Days, CancellationToken.None);
            var sources = new List<ActivitySource>();
            foreach (var project in options.Projects)
            {
                if (project.Repository is { } git) sources.Add(new(project.Id, "git", git));
                if (project.Reports is { } reports) sources.Add(new(project.Id, "ci", reports));
            }
            await store.SetSourcesAsync(sources, CancellationToken.None);
        }
        Coverage = "";
        LastCompleteImport = null;
        nextImport = default;
        ready = true;
        if (windows.Count != 0 && options.Projects.Length > 0) (timer ??= NewTimer()).Start();
        Changed?.Invoke();
    }

    public Task<ActivityPage> QueryAsync(ActivityQuery query, CancellationToken token) =>
        Store.QueryAsync(query, token);
    public Task<IReadOnlyList<ActivityItem>> FailuresAsync(ActivityQuery query, CancellationToken token) =>
        Store.FailuresAsync(query.Projects, query.From, query.To, token, query.Unread);
    public Task<ActivityItem?> FindAsync(Guid project, string key) => Store.FindAsync(project, key, default);
    public Task MarkReadAsync(Guid project, long through) =>
        Store.MarkReadAsync(project, through, CancellationToken.None);

    internal void Silence(Guid project, bool mute)
    {
        Suggestions.Silence(project, mute ? DateTimeOffset.MaxValue : DateTimeOffset.Now.AddMinutes(30));
        Changed?.Invoke();
    }

    public bool StillWaiting(ActivityItem item)
    {
        return windows.Values.SelectMany(capture => capture()).Any(p =>
            p.Generation == item.Generation && p.Session.Id == item.SessionId && p.Profile == item.ProfileId &&
            p.Agent is { State: AgentDisplayState.Waiting } status && status.ChangedUtcTicks == item.Occurred.UtcTicks &&
            item.Target == $"{p.Workspace:N}/{p.Screen:N}/{p.Pane:N}");
    }

    public async Task<bool> StillAllowedAsync(int revision, CancellationToken token)
    {
        if (!ready || revision != Revision) return false;
        var ids = Options.Ids;
        var catalog = await Task.Run(() => stores.Projects().Load(), token);
        token.ThrowIfCancellationRequested();
        if (!ready || revision != Revision) return false;
        if (!ids.Except(catalog.Projects.Select(project => project.Id)).Any()) return true;
        await RefreshAsync(true);
        return false;
    }

    private void Invalidate()
    {
        Revision++;
        ScopeChanged?.Invoke();
    }

    internal async Task DeleteAsync(ActivityItem item)
    {
        await Store.DeleteAsync(item.ProjectId, item.Key, CancellationToken.None);
        Invalidate();
        Changed?.Invoke();
    }

    internal async Task ForgetRunsAsync(IReadOnlyList<Guid> runs)
    {
        collecting?.Cancel();
        await operations.WaitAsync();
        try
        {
            if (SavedStore() is not { } saved) return;
            Invalidate();
            Waiting = Waiting.Where(item => item.SessionId is not { } id || !runs.Contains(id)).ToArray();
            await saved.DeleteRunsAsync(runs, CancellationToken.None);
            Changed?.Invoke();
        }
        finally { operations.Release(); }
    }

    public async Task AddDecisionAsync(ActivityItem item)
    {
        await Store.AppendAsync([item], CancellationToken.None);
        Changed?.Invoke();
    }

    private void Request()
    {
        if (pending || !ready || windows.Count == 0 || Options.Projects.Length == 0) return;
        pending = true;
        Dispatcher.UIThread.Post(() => { pending = false; _ = RefreshAsync(false); }, DispatcherPriority.Background);
    }

    internal async Task RefreshAsync(bool force)
    {
        if (force) await operations.WaitAsync();
        else if (!await operations.WaitAsync(0)) return;
        try
        {
            if (!ready || windows.Count == 0 || Options.Projects.Length == 0) return;
            using var cancel = new CancellationTokenSource();
            collecting = cancel;
            var token = cancel.Token;
            var captured = windows.Values.SelectMany(capture => capture()).ToArray();
            var import = force || nextImport <= DateTimeOffset.UtcNow;
            var batch = await Task.Run(() => ActivityCollector.CollectAsync(stores, Options, captured, import, token),
                token);
            token.ThrowIfCancellationRequested();
            if (batch.ScopeChanged)
            {
                await ApplyAsync(await VerifyProjectsAsync(Options), []);
                Request();
                return;
            }
            var additions = batch.Rows.Where(row => !known.Contains((row.ProjectId, row.Key))).ToArray();
            if (additions.Length > 0)
            {
                await Store.AppendAsync(additions, token);
                if (known.Count > 20000) known.Clear();
                known.UnionWith(additions.Select(row => (row.ProjectId, row.Key)));
            }
            var changed = !Waiting.SequenceEqual(batch.Waiting);
            Waiting = batch.Waiting;
            if (import)
            {
                nextImport = DateTimeOffset.UtcNow.AddSeconds(60);
                Coverage = batch.Coverage;
                if (Coverage.Length == 0) LastCompleteImport = DateTimeOffset.Now;
            }
            if (changed || import || additions.Length > 0) Changed?.Invoke();
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (AssistantOptions.Expected(e))
        {
            Coverage = "Memory update failed. Some activity may be missing.";
            Waiting = [];
            Changed?.Invoke();
        }
        finally { collecting = null; operations.Release(); }
    }
}
