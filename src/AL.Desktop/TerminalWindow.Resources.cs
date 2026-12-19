using AL.Session.Contracts;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private ResourceSampleCoordinator samples = null!;
    private SessionInspectorView inspectorView = null!;
    private ResourcesView resourcesPage = null!;

    private void ConfigureResources()
    {
        inspectorView = new(Surface, Text, Muted, Accent, ThemeBorder, ThemeSelected);
        resourcesPage = new(Surface, Text, Muted, Accent, ThemeBorder, ThemeSelected);
        resourcesPage.Manage += () => _ = OpenBudgetsAsync();
        samples = new ResourceSampleCoordinator(state =>
        {
            if (closing || state.Target != CurrentResourceTarget()) return;
            inspectorView.Update(state);
            resourcesPage.Update(state);
        });
        inspectorView.Reload += ReloadResources;
        resourcesPage.Reload += ReloadResources;
        inspectorView.OpenResources += () => OpenWorkspaceTool("Resources");
        inspectorView.ApplyLimit += ApplySessionLimit;
        resourcesPage.ApplyLimit += ApplySessionLimit;
    }

    private ResourceTarget CurrentResourceTarget()
    {
        var owner = ActiveController;
        return new(owner.Generation, ActiveViewId, owner.Current?.Id ?? Guid.Empty,
            owner.Current?.Epoch ?? 0, owner.Current?.Exited == true, owner.ActiveWriter, activeViewRevision);
    }

    private void ReloadResources() => SyncResourceTarget(force: true);

    private ResourceViewState ResourceState()
    {
        var session = ActiveController.Current;
        return new(CurrentResourceTarget(), session, session is null ? "No session" : ShellName(session.Shell),
            null, null, null, true);
    }

    private void SyncResourceTarget(bool force = false)
    {
        if (closing || !inspectorDock.IsVisible && tools.Current != "Resources")
        {
            samples.Clear();
            return;
        }
        var state = ResourceState();
        var owner = ActiveController;
        _ = samples.SelectAsync(state, token => ReadSampleAsync(owner, state, null, token), force);
    }

    private static async Task<ResourceViewState> ReadSampleAsync(SessionController owner, ResourceViewState state,
        int? basisPoints, CancellationToken token)
    {
        if (!owner.Connected) return state with { Message = "Session host offline." };
        TerminalResourceSnapshot? resources = null;
        if (state.Session is { Exited: false } session)
            resources = basisPoints is int limit
                ? await SessionCpuLimit.ApplyAsync(owner, state.Target.Writer, limit, token)
                : await owner.ReadResourcesAsync(session.Id, null, null, token);
        var domains = await owner.ReadDomainsAsync(token);
        return state with { Resources = resources, Domains = domains,
            Message = resources is null ? "Select a running session." : null };
    }

    private void ApplySessionLimit(ResourceTarget target, int basisPoints)
    {
        if (closing || target != CurrentResourceTarget() || target.Writer is null ||
            !inspectorDock.IsVisible && tools.Current != "Resources")
        {
            controller.SetMessage("Session control changed. Check the current input owner.");
            SyncResourceTarget();
            return;
        }
        var state = ResourceState();
        var owner = ActiveController;
        _ = samples.LoadAsync(token => ReadSampleAsync(owner, state, basisPoints, token));
    }

    private Task<string> ShowResourcesAsync(Guid view)
    {
        if (view != ActiveViewId) return Task.FromResult("The selected session is unavailable.");
        SetInspector(true);
        return Task.FromResult("Resource inspector opened.");
    }
}
