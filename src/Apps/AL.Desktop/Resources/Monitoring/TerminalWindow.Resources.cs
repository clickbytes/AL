namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private ResourcePresenter samples = null!;
    private SessionInspectorView inspectorView = null!;
    private ResourcesView resourcesPage = null!;

    private void ConfigureResources()
    {
        inspectorView = new(Surface, Text, Muted, Accent, ThemeBorder, ThemeSelected);
        resourcesPage = new(Surface, Text, Muted, Accent, ThemeBorder, ThemeSelected);
        resourcesPage.Manage += () => _ = OpenBudgetsAsync();
        samples = new ResourcePresenter(CurrentResourceSelection, inspectorView.Update, resourcesPage.Update);
        inspectorView.Reload += ReloadResources;
        resourcesPage.Reload += ReloadResources;
        inspectorView.OpenResources += () => OpenWorkspaceTool("Resources");
        inspectorView.ApplyLimit += ApplySessionLimit;
        resourcesPage.ApplyLimit += ApplySessionLimit;
    }

    private ResourceSelection CurrentResourceSelection()
    {
        if (closing) return default;
        var owner = ActiveController;
        var target = new ResourceTarget(owner.Generation, ActiveViewId, owner.Current?.Id ?? Guid.Empty,
            owner.Current?.Epoch ?? 0, owner.Current?.Exited == true, owner.ActiveWriter, navigation.Revision);
        return new(owner, target, inspectorDock.IsVisible, tools.Current == "Resources");
    }

    private void ReloadResources() => SyncResourceTarget(force: true);

    private void SyncResourceTarget(bool force = false) => _ = samples.SyncAsync(force);

    private void ApplySessionLimit(ResourceTarget target, int basisPoints)
    {
        if (closing || samples.TryApply(target, basisPoints)) return;
        controller.SetMessage("Session control changed. Check the current input owner.");
        SyncResourceTarget();
    }

    private Task<string> ShowResourcesAsync(Guid view)
    {
        if (view != ActiveViewId) return Task.FromResult("The selected session is unavailable.");
        SetInspector(true);
        return Task.FromResult("Resource inspector opened.");
    }
}
