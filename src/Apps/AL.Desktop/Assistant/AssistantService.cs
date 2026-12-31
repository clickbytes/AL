using AL.Memory;
using Avalonia.Threading;

namespace AL.Desktop;

/// <summary>One UI-thread coordinator and background writer for every open window.</summary>
internal sealed class AssistantService
{
    internal static AssistantService Shared { get; } = new();
    private readonly Dictionary<object, Func<IEnumerable<PaneObservation>>> windows = [];
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(5) };
    private readonly SemaphoreSlim operations = new(1, 1);
    private readonly HashSet<(Guid Project, string Key)> known = [];
    private readonly HashSet<Guid> approved = [];
    private ActivityStore? store;
    private DateTimeOffset nextImport;
    private bool pending;
    private bool ready;
    private CancellationTokenSource? collecting;
    internal AssistantOptions Options { get; private set; } = AssistantOptions.Empty;
    internal ActivityStore Store => ready && store is not null ? store :
        throw new InvalidOperationException("Set up memory first.");
    internal bool Ready => ready;
    internal Task Closed { get; private set; } = Task.CompletedTask;
    internal event Action? Changed;
    internal event Action? ScopeChanged;
    internal string Coverage { get; private set; } = "";
    internal ActivityItem[] Waiting { get; private set; } = [];
    internal AssistantSuggestions Suggestions { get; } = new();
    internal int Revision { get; private set; }

    private AssistantService() => timer.Tick += (_, _) => Request();

    internal void Register(object window, Func<IEnumerable<PaneObservation>> capture)
    {
        windows[window] = capture;
        if (windows.Count != 1) return;
        AgentStates.Shared.Changed += Request;
        _ = InitializeAsync();
    }

    internal void Release(object window)
    {
        windows.Remove(window);
        if (windows.Count != 0) return;
        AgentStates.Shared.Changed -= Request;
        timer.Stop();
        collecting?.Cancel();
        approved.Clear();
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
            Waiting = [];
            Coverage = "";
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
            var settings = await Task.Run(AssistantOptions.Load);
            await ApplyAsync(await VerifyProjectsAsync(settings));
        }
        catch (Exception e) when (AssistantOptions.Expected(e))
        {
            Coverage = "Could not open memory. Check AL Assistant settings.";
            Changed?.Invoke();
        }
        finally { operations.Release(); }
        Request();
    }

    private static async Task<AssistantOptions> VerifyProjectsAsync(AssistantOptions options)
    {
        if (options.Projects.Length == 0) return options;
        var catalog = await Task.Run(() => WorkspaceStorage.Projects().Load());
        var current = options.Projects.Where(p => catalog.Projects.Any(entry => entry.Id == p.Id)).ToArray();
        if (current.Length == options.Projects.Length) return options;
        var reduced = options with { Projects = current };
        await Task.Run(reduced.Save);
        return reduced;
    }

    internal async Task<bool> SaveAsync(AssistantOptions options, AssistantOptions expected)
    {
        collecting?.Cancel();
        await operations.WaitAsync();
        try
        {
            if (!ReferenceEquals(Options, expected)) return false;
            var verified = await VerifyProjectsAsync(options);
            if (ReferenceEquals(options, verified)) await Task.Run(options.Save);
            await ApplyAsync(verified);
        }
        finally { operations.Release(); }
        Request();
        return true;
    }

    private async Task ApplyAsync(AssistantOptions options)
    {
        timer.Stop();
        ready = false;
        approved.Clear();
        Options = options;
        known.Clear();
        Waiting = [];
        Invalidate();
        if (options.Projects.Length > 0 || store is not null || File.Exists(Path.Combine(AssistantOptions.Root, "memory.db")))
        {
            store ??= await Task.Run(() => new ActivityStore(Path.Combine(AssistantOptions.Root, "memory.db")));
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
        nextImport = default;
        ready = true;
        if (windows.Count != 0 && options.Projects.Length > 0) timer.Start();
        Changed?.Invoke();
    }

    internal bool Approved(IEnumerable<Guid> projects) => projects.All(approved.Contains);
    internal void Approve(IEnumerable<Guid> projects) => approved.UnionWith(projects);

    internal void Silence(Guid project, bool mute)
    {
        Suggestions.Silence(project, mute ? DateTimeOffset.MaxValue : DateTimeOffset.Now.AddMinutes(30));
        Changed?.Invoke();
    }

    internal bool StillWaiting(ActivityItem item)
    {
        return windows.Values.SelectMany(capture => capture()).Any(p =>
            p.Generation == item.Generation && p.Session.Id == item.SessionId && p.Profile == item.ProfileId &&
            p.Agent is { State: AgentDisplayState.Waiting } status && status.ChangedUtcTicks == item.Occurred.UtcTicks &&
            item.Target == $"{p.Workspace:N}/{p.Screen:N}/{p.Pane:N}");
    }

    internal async Task<bool> StillAllowedAsync(int revision, CancellationToken token)
    {
        if (!ready || revision != Revision) return false;
        var ids = Options.Ids;
        var catalog = await Task.Run(() => WorkspaceStorage.Projects().Load(), token);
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
            if (store is null) return;
            Invalidate();
            Waiting = Waiting.Where(item => item.SessionId is not { } id || !runs.Contains(id)).ToArray();
            await store.DeleteRunsAsync(runs, CancellationToken.None);
            Changed?.Invoke();
        }
        finally { operations.Release(); }
    }

    internal async Task AddDecisionAsync(ActivityItem item)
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
            var batch = await Task.Run(() => ActivityCollector.CollectAsync(Options, captured, import, token), token);
            token.ThrowIfCancellationRequested();
            if (batch.ScopeChanged)
            {
                await ApplyAsync(await VerifyProjectsAsync(Options));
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
