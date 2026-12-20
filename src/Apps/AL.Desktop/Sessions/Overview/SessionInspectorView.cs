using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed class SessionInspectorView : Border
{
    private readonly ResourceDisplay display;
    internal ResourceHistoryView History { get; }

    private readonly TextBlock summary;
    private readonly TextBlock context;
    private readonly TextBlock terminalHeading;
    private readonly TextBlock cpuPolicy;

    internal void ShowCpuPolicy(string text) => cpuPolicy.Text = text;

    internal void UpdateSummary(string session, string terminal)
    {
        summary.Text = session;
        context.Text = terminal;
    }

    private readonly Button unpin;
    internal void SetPinned(bool pinned)
    {
        unpin.IsVisible = pinned;
        terminalHeading.Text = pinned ? "Pinned terminal" : "Selected terminal";
    }
    internal event Action? Unpin;
    internal event Action? Reload;
    internal event Action<ResourceTarget, int>? ApplyLimit;
    internal event Action? OpenResources;

    internal SessionInspectorView(IBrush surface, IBrush text, IBrush muted, IBrush accent, IBrush border, IBrush selected)
    {
        Background = surface;
        BorderBrush = border;
        BorderThickness = new Thickness(1, 0, 0, 0);
        var resources = ResourceDisplay.ActionButton("InspectorOpenResources", "Resources", text, border);
        resources.Click += (_, _) => OpenResources?.Invoke();
        unpin = ResourceDisplay.ActionButton("InspectorUnpin", "Unpin terminal", text, border);
        unpin.IsVisible = false;
        unpin.Click += (_, _) => Unpin?.Invoke();
        History = new ResourceHistoryView(text, muted, accent);
        display = new ResourceDisplay("Inspector", text, muted, accent, border, resources);
        display.Reload += () => Reload?.Invoke();
        display.ApplyLimit += (target, value) => ApplyLimit?.Invoke(target, value);
        summary = ResourceDisplay.Label("", text);
        summary.Name = "InspectorSessionSummary";
        terminalHeading = WorkspaceStyle.SectionHeading("Selected terminal", accent);
        context = ResourceDisplay.Label("", muted);
        cpuPolicy = ResourceDisplay.Label("", muted);
        Child = new ScrollViewer { Content = new StackPanel
        {
            Children =
            {
                ResourceDisplay.Strip(WorkspaceStyle.SectionHeading("Session", accent), border),
                ResourceDisplay.Inset(summary),
                ResourceDisplay.Strip(terminalHeading, border),
                ResourceDisplay.Inset(context),
                ResourceDisplay.Inset(cpuPolicy),
                unpin,
                History,
                display
            }
        } };
    }

    internal void Update(ResourceViewState state) => display.Update(state);
}
