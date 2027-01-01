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
    private readonly TextBlock cpu;
    private readonly TextBlock memory;
    private readonly TextBlock processes;
    private readonly Control readings;
    private readonly StackPanel limits;

    internal void ShowCpuPolicy(string text) => cpuPolicy.Text = text;

    internal void UpdateSummary(string session, string terminal)
    {
        summary.Text = session;
        context.Text = terminal;
    }

    /// <summary>Shows what the terminal uses. A value without a reading is hidden.</summary>
    internal void ShowReadings(TerminalResourceSample? sample)
    {
        Show(cpu, sample?.CpuBasisPoints is { } share ? $"CPU {ResourceFormatting.Share(share)}" : null);
        Show(memory, sample?.CurrentCommitBytes is { } bytes ? $"Memory {ResourceFormatting.Bytes(bytes)}" : null);
        Show(processes, sample?.Processes is { } count ? $"Processes {count}" : null);
        readings.IsVisible = cpu.IsVisible || memory.IsVisible || processes.IsVisible;
    }

    private static void Show(TextBlock line, string? value)
    {
        line.Text = value;
        line.IsVisible = value is not null;
    }

    private readonly Button unpin;
    internal void SetPinned(bool pinned)
    {
        unpin.IsVisible = pinned;
        terminalHeading.Text = pinned ? "Pinned terminal" : "Selected terminal";
    }
    internal event Action? Unpin;
    internal event Action? Reload;
    internal event Action<ResourceTarget, AL.Session.Contracts.TerminalJobLimits>? ApplyLimit;
    internal event Action? OpenResources;

    internal SessionInspectorView(IBrush surface, IBrush text, IBrush muted, IBrush accent, IBrush border)
    {
        Background = surface;
        BorderBrush = border;
        BorderThickness = new Thickness(1, 0, 0, 0);
        var resources = WorkspaceButtonStyle.CreateOutline("Open Resources", text, border, "InspectorOpenResources");
        resources.Click += (_, _) => OpenResources?.Invoke();
        unpin = WorkspaceButtonStyle.CreateOutline("Unpin", text, border, "InspectorUnpin");
        unpin.IsVisible = false;
        unpin.Click += (_, _) => Unpin?.Invoke();
        History = new ResourceHistoryView(text, muted, accent) { IsVisible = false };
        display = new ResourceDisplay("Inspector", text, muted, accent, border);
        display.Reload += () => Reload?.Invoke();
        display.ApplyLimit += (target, value) => ApplyLimit?.Invoke(target, value);
        summary = WorkspaceStyle.Label("", text);
        summary.Name = "InspectorSessionSummary";
        terminalHeading = WorkspaceStyle.SectionHeading("Selected terminal", accent);
        context = WorkspaceStyle.Label("", muted);
        cpuPolicy = WorkspaceStyle.Label("", muted);
        cpu = WorkspaceStyle.Label("", text);
        memory = WorkspaceStyle.Label("", text);
        ToolTip.SetTip(memory, "Memory committed now, which is not the same as RAM in use.");
        processes = WorkspaceStyle.Label("", text);
        readings = WorkspaceStyle.Inset(new StackPanel { Children = { cpu, memory, processes } });
        limits = new StackPanel
        {
            IsVisible = false,
            Children =
            {
                display,
                WorkspaceStyle.Inset(ResourceDisplay.DetailsSection(display.Details, text, "InspectorDetails"))
            }
        };
        ShowReadings(null);
        Child = new ScrollViewer { Content = new StackPanel
        {
            Children =
            {
                WorkspaceStyle.Strip(WorkspaceStyle.SectionHeading("Session", accent), border),
                WorkspaceStyle.Inset(summary),
                WorkspaceStyle.Strip(terminalHeading, border),
                WorkspaceStyle.Inset(context),
                WorkspaceStyle.Inset(cpuPolicy),
                readings,
                History,
                limits,
                WorkspaceStyle.Inset(new WrapPanel { ItemSpacing = 8, LineSpacing = 4, Children = { resources, unpin } })
            }
        } };
    }

    internal void Update(ResourceViewState state)
    {
        // Without a terminal there are no limits to show or change, not even a failure to read them.
        limits.IsVisible = state.Target.Session != Guid.Empty && (state.Resources is not null || state.Failure is not null);
        display.Update(state);
    }
}
