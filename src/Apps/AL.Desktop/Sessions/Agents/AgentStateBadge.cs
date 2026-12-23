using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>A still icon with its own shape for each state, with or without text. Hidden without a state.</summary>
internal sealed class AgentStateBadge : StackPanel
{
    private readonly AgentStateBrushes brushes;
    private (AgentStatus? Status, bool WithText) shown;

    internal AgentStateBadge(AgentStateBrushes brushes)
    {
        this.brushes = brushes;
        Orientation = Orientation.Horizontal;
        Spacing = 4;
        VerticalAlignment = VerticalAlignment.Center;
        // Hit testing over the whole badge keeps its tooltip reachable.
        Background = Brushes.Transparent;
        IsVisible = false;
    }

    internal AgentStatus? Status => shown.Status;

    internal void Show(AgentStatus? status, bool withText = false)
    {
        if (shown == (status, withText)) return;
        shown = (status, withText);
        IsVisible = status is not null;
        Children.Clear();
        var description = status?.Description;
        AutomationProperties.SetName(this, description ?? "");
        ToolTip.SetTip(this, description);
        if (status is null) return;
        SetValue(TextElement.ForegroundProperty, brushes.For(status.State));
        Children.Add(WorkspaceStyle.Icon(Shape(status.State)));
        if (withText)
            Children.Add(new TextBlock
            {
                Text = status.Text, FontSize = 11, VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            });
    }

    internal static WorkspaceIcon Shape(AgentDisplayState state) => state switch
    {
        AgentDisplayState.Working => WorkspaceIcon.AgentWorking,
        AgentDisplayState.Waiting => WorkspaceIcon.AgentWaiting,
        AgentDisplayState.Done => WorkspaceIcon.AgentDone,
        _ => WorkspaceIcon.AgentFailed
    };
}
