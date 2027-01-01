using AL.Session.Contracts;

namespace AL.Desktop;

internal readonly record struct ResourceSelection(SessionController Owner, ResourceTarget Target,
    bool Inspector, bool Page)
{
    internal bool Visible => Inspector || Page;
}

// One sample feeds both views. Opening a second view replays the last sample without
// a host round trip or resetting an editor that was already visible.
internal sealed class ResourcePresenter
{
    private readonly Func<ResourceSelection> selection;
    private readonly Action<ResourceViewState> inspector;
    private readonly Action<ResourceViewState> page;
    private readonly ResourceSampleCoordinator samples;
    private ResourceViewState? latest;
    private bool inspectorVisible;
    private bool pageVisible;

    internal ResourcePresenter(Func<ResourceSelection> selection, Action<ResourceViewState> inspector,
        Action<ResourceViewState> page)
    {
        this.selection = selection;
        this.inspector = inspector;
        this.page = page;
        samples = new(Publish);
    }

    internal bool Loading => latest is { Busy: true };

    internal void Clear()
    {
        latest = null;
        inspectorVisible = pageVisible = false;
        samples.Clear();
    }

    internal Task SyncAsync(bool force)
    {
        var next = selection();
        if (!next.Visible)
        {
            Clear();
            return Task.CompletedTask;
        }
        if (!force && samples.Target == next.Target)
        {
            if (latest is { } existing && existing.Target == next.Target)
                Render(next, existing, replay: true);
            return Task.CompletedTask;
        }
        var session = next.Owner.Generation == next.Target.Generation && next.Owner.Current?.Id == next.Target.Session
            ? next.Owner.Current : null;
        var state = new ResourceViewState(next.Target, session,
            session is null ? "No session" : WorkspaceStyle.ProfileLabel(session.Shell), null, null, null, true);
        return samples.SelectAsync(state, token => ReadSampleAsync(next.Owner, state, null, token), force);
    }

    internal bool TryApply(ResourceTarget target, TerminalJobLimits limits)
    {
        var current = selection();
        if (!current.Visible || current.Target != target || samples.Target != target ||
            latest is not { CanApply: true } state || state.Target != target) return false;
        _ = samples.LoadAsync(token => ReadSampleAsync(current.Owner, state, limits, token));
        return true;
    }

    private void Publish(ResourceViewState state)
    {
        var current = selection();
        if (!current.Visible || state.Target != current.Target) return;
        latest = state;
        Render(current, state, replay: false);
    }

    private void Render(ResourceSelection current, ResourceViewState state, bool replay)
    {
        var showInspector = current.Inspector && (!replay || !inspectorVisible);
        var showPage = current.Page && (!replay || !pageVisible);
        inspectorVisible = current.Inspector;
        pageVisible = current.Page;
        if (showInspector) inspector(state);
        if (showPage) page(state);
    }

    private static async Task<ResourceViewState> ReadSampleAsync(SessionController owner, ResourceViewState state,
        TerminalJobLimits? limits, CancellationToken token)
    {
        if (!owner.Connected) return state with { Message = "Session host offline.", Failure = PresentationPhase.Error };
        TerminalResourceSnapshot? resources = null;
        if (state.Session is { Exited: false } session)
            resources = limits is { } wanted
                ? await SessionLimitWrite.ApplyAsync(owner, state.Target.Writer, wanted, token)
                : await owner.ReadResourcesAsync(session.Id, null, null, token);
        var domains = await owner.ReadDomainsAsync(token);
        return state with { Resources = resources, Domains = domains, Failure = null,
            Message = resources is null ? "Select a running session." : null };
    }

}
