using AL.Session.Contracts;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed class PaneResourcesFlyout : StackPanel
{
    private readonly TextBlock title;
    private readonly TextBlock location;
    private readonly TextBlock status;
    private readonly TextBlock cpuNow;
    private readonly TextBlock memory;
    private readonly TextBlock applied;
    private readonly TextBlock source;
    internal ResourceHistoryView History { get; }
    private readonly Button adjust;
    private readonly TerminalLimitEditor editor;
    private readonly StackPanel editing;

    internal event Action<ResourceTarget, TerminalJobLimits>? ApplyLimit;

    internal PaneResourcesFlyout(IBrush text, IBrush muted, IBrush accent, IBrush border,
        Action openResources, Action? pin = null, Action? pinInTerminal = null, bool pinnedInTerminal = false)
    {
        Name = "PaneResourcesFlyout";
        Width = 252;
        Spacing = 6;

        title = WorkspaceStyle.Label("Terminal resources", text);
        title.FontWeight = FontWeight.SemiBold;
        location = WorkspaceStyle.Label("", muted);
        status = WorkspaceStyle.Label("Waiting for the host…", muted);
        AutomationProperties.SetLiveSetting(status, AutomationLiveSetting.Polite);
        Children.Add(title);
        Children.Add(location);
        Children.Add(status);

        cpuNow = AddReading("CPU now", text, muted);
        memory = AddReading("Peak memory", text, muted);
        applied = AddReading("CPU limit applied", text, muted);
        History = new ResourceHistoryView(text, muted, accent);
        Children.Add(History);
        source = WorkspaceStyle.Label("", muted);
        Children.Add(source);

        adjust = WorkspaceButtonStyle.CreateOutline("Adjust temporarily…", text, border, "PaneResourcesAdjust");
        adjust.IsEnabled = false;
        adjust.HorizontalAlignment = HorizontalAlignment.Left;
        Children.Add(adjust);

        editor = new TerminalLimitEditor("PaneResources", text, muted, accent, border);
        editor.ApplyLimit += (target, value) => ApplyLimit?.Invoke(target, value);
        var cancel = WorkspaceButtonStyle.CreateOutline("Close editor", text, border, "PaneResourcesCancel");
        cancel.HorizontalAlignment = HorizontalAlignment.Left;
        editing = new StackPanel { IsVisible = false, Spacing = 6, Children = { editor, cancel } };
        Children.Add(editing);
        adjust.Click += (_, _) => { editing.IsVisible = true; adjust.IsVisible = false; };
        cancel.Click += (_, _) => { editing.IsVisible = false; adjust.IsVisible = true; adjust.Focus(); };

        var links = new WrapPanel { Orientation = Orientation.Horizontal };
        var resources = WorkspaceButtonStyle.CreateOutline("Open Resources", text, border, "PaneResourcesOpen");
        resources.Click += (_, _) => openResources();
        links.Children.Add(resources);
        if (pin is not null)
        {
            var pinButton = WorkspaceButtonStyle.CreateOutline("Pin to sidebar", text, border, "PaneResourcesPin");
            pinButton.Click += (_, _) => pin();
            links.Children.Add(pinButton);
        }
        if (pinInTerminal is not null)
        {
            var terminalPin = WorkspaceButtonStyle.CreateOutline(
                pinnedInTerminal ? "Unpin chart" : "Pin chart in terminal",
                text, border, "PaneResourcesTerminalPin");
            terminalPin.Click += (_, _) => pinInTerminal();
            links.Children.Add(terminalPin);
        }
        Children.Add(links);
    }

    internal void Update(ResourceViewState state, string? context = null, string? policy = null,
        int? cpuBasisPoints = null)
    {
        title.Text = string.IsNullOrWhiteSpace(state.Shell) ? "Terminal resources"
            : state.Shell.Equals("ssh", StringComparison.OrdinalIgnoreCase) ? "Local SSH client" : state.Shell;
        location.Text = context;
        location.IsVisible = !string.IsNullOrWhiteSpace(context);
        status.Text = state.Target.Exited || state.Session is { Exited: true } ? "Terminal ended."
            : state.Message ?? (state.Busy ? "Waiting for the host…"
                : state.Target.Generation == Guid.Empty ? "Session host unavailable."
                : state.Target.Writer is null ? "Read-only. Take control to adjust the limit."
                : state.CanApply ? "In control" : "Limit adjustment unavailable.");
        UpdateCpu(cpuBasisPoints);
        memory.Text = ResourceFormatting.Memory(state.Resources?.PeakJobMemoryBytes);
        var limit = state.Resources?.LocalCpuBasisPoints;
        applied.Text = limit is { State: ResourceReadingState.Known, Value: { } cap }
            ? $"{ResourceFormatting.Percent(cap)} of host CPU" : ResourceFormatting.Cpu(limit);
        ShowPolicy(policy);
        adjust.IsEnabled = state.CanApply;
        editor.Update(state);
    }

    internal void UpdateCpu(int? basisPoints) =>
        cpuNow.Text = basisPoints is { } usage ? ResourceFormatting.Percent(usage) : "Unavailable";

    internal void ShowPolicy(string? policy)
    {
        source.Text = policy;
        source.IsVisible = !string.IsNullOrWhiteSpace(policy);
    }

    private TextBlock AddReading(string name, IBrush text, IBrush muted)
    {
        var value = WorkspaceStyle.Label("Unavailable", text);
        value.TextAlignment = TextAlignment.Right;
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*") };
        row.Children.Add(WorkspaceStyle.Label(name, muted));
        Grid.SetColumn(value, 1);
        row.Children.Add(value);
        Children.Add(row);
        return value;
    }
}
