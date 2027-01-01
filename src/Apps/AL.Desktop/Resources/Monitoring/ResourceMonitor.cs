using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>Owns the one outstanding sample and policy read shared between the page, dock and flyout.</summary>
internal sealed class ResourceMonitor : IDisposable
{
    private readonly ResourcePresenter samples;
    private readonly InspectorCpuPolicy policy;
    private readonly ResourceFocus focus;
    private readonly Func<bool> details;
    private readonly ResourceInspector inspector;
    private readonly SessionInspectorView view;
    private readonly ResourcePage page;
    private bool disposed;

    internal ResourceMonitor(ResourceFocus focus, Func<bool> details, IWindowLife life, BudgetWorkspace budgets,
        INotices notices, ResourceInspector inspector, SessionInspectorView view, ResourcePage page, ResourcesView rows)
    {
        this.focus = focus;
        this.details = details;
        this.inspector = inspector;
        this.view = view;
        this.page = page;
        policy = new(life, budgets, notices, Selection, Visible, label =>
        {
            view.ShowCpuPolicy(label);
            Popup.Content?.ShowPolicy(label);
        });
        samples = new ResourcePresenter(Selection, Update, rows.Update);
        view.Reload += Reload;
        view.Unpin += () =>
        {
            focus.Unpin();
            Sync();
        };
        view.OpenResources += () => _ = UiCommand.RunAsync(
            () => page.OpenAsync(focus.Pinned ? focus.Inspected?.Session : null), "Open Resources");
        view.ApplyLimit += Apply;
    }

    internal PaneResourcePopup Popup { get; set; } = null!;
    internal bool Loading => samples.Loading;
    private bool Visible() => !disposed && (details() || focus.Flyout);
    private ResourceSelection Selection() => disposed ? default : focus.Select(page.Visible, details());

    private void Update(ResourceViewState state)
    {
        if (!Visible()) return;
        inspector.Update(state, Popup.Content);
        if (state.Busy || state.Session is null)
        {
            policy.Clear();
            view.ShowCpuPolicy("");
        }
        else _ = policy.ShowAsync(state.Target);
    }

    internal void Summary() => inspector.Summary(Popup.Content);
    internal void Sync() => _ = samples.SyncAsync(force: false);
    internal void Reload() => _ = samples.SyncAsync(force: true);

    internal void Apply(ResourceTarget target, TerminalJobLimits limits)
    {
        if (!disposed) _ = policy.ApplyAsync(samples, target, limits);
    }

    internal Task<string> ShowAsync(Guid viewId, Guid? active, Action show)
    {
        if (viewId != active) return Task.FromResult("The selected session is unavailable.");
        Popup.Hide();
        focus.Unpin();
        show();
        return Task.FromResult("Resource inspector opened.");
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        policy.Clear();
        samples.Clear();
        Popup.Hide();
    }
}
