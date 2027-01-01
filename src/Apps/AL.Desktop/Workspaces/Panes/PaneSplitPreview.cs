using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace AL.Desktop;

// Show the proposed half without splitting the terminal grid or intercepting its input.
internal sealed class PaneSplitPreview : IDisposable
{
    private readonly IDisposable delay;
    private Grid? overlay;

    internal PaneSplitPreview(TerminalView terminal, WorkspaceAxis axis, IBrush accent, Func<bool> current)
    {
        delay = DispatcherTimer.RunOnce(() =>
        {
            if (!current() || !terminal.IsEffectivelyVisible || terminal.Parent is not Grid layer) return;
            var target = new Border
            {
                Name = "ProposedPane", Margin = new Thickness(3), BorderThickness = new Thickness(2),
                BorderBrush = accent, Opacity = .8
            };
            overlay = new Grid { IsHitTestVisible = false, Children = { target } };
            if (axis == WorkspaceAxis.Horizontal)
            {
                overlay.ColumnDefinitions = new ColumnDefinitions("*,*");
                Grid.SetColumn(target, 1);
            }
            else
            {
                overlay.RowDefinitions = new RowDefinitions("*,*");
                Grid.SetRow(target, 1);
            }
            layer.Children.Add(overlay);
        }, TimeSpan.FromMilliseconds(180));
    }

    public void Dispose()
    {
        delay.Dispose();
        if (overlay?.Parent is Grid layer) layer.Children.Remove(overlay);
        overlay = null;
    }
}
