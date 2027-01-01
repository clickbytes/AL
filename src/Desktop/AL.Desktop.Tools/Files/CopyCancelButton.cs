using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;

namespace AL.Desktop;

/// <summary>Cancel beside the progress of a copy, for as long as the copy runs.</summary>
internal sealed class CopyCancelButton : IDisposable
{
    private readonly Panel row;
    private readonly Button button;

    private CopyCancelButton(Panel row, Button button)
    {
        this.row = row;
        this.button = button;
    }

    // The Files window and the status bar both lay the indicator out in a DockPanel.
    internal static CopyCancelButton Beside(BusyIndicator indicator, Action cancel)
    {
        var button = WorkspaceButtonStyle.Create(WorkspaceButtonSize.Compact);
        button.Name = "CancelCopy";
        button.Content = "Cancel";
        button.HorizontalAlignment = HorizontalAlignment.Left;
        button.Margin = new Avalonia.Thickness(8, 0);
        ToolTip.SetTip(button, "Cancel the copy");
        AutomationProperties.SetName(button, "Cancel the copy");
        button.Click += (_, _) =>
        {
            button.IsEnabled = false;
            cancel();
        };
        var row = (Panel)indicator.Parent!;
        DockPanel.SetDock(button, Dock.Left);
        row.Children.Insert(row.Children.IndexOf(indicator) + 1, button);
        return new(row, button);
    }

    public void Dispose() => row.Children.Remove(button);
}
