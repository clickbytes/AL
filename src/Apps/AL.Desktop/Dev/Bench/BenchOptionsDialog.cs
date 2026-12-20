using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

// What to run and where the text report goes. Remembered by the window until it closes.
internal sealed record BenchOptions(BenchScope Scope, BenchProfile Profile, BenchReportPlacement Placement)
{
    internal static BenchOptions Default { get; } =
        new(BenchScope.ThisTerminal, BenchProfile.Standard, BenchReportPlacement.EachTerminal);

    // Parallel runs compete for CPU and limits, soak runs are long: both ask before typing into terminals.
    internal bool NeedsConfirmation => Scope == BenchScope.ScreenParallel || Profile == BenchProfile.Soak;

    // One terminal has nothing to merge, so the placement only matters for screen runs.
    internal BenchOptions Normalized => Scope == BenchScope.ThisTerminal ? this with { Placement = BenchReportPlacement.EachTerminal } : this;
}

internal static class BenchOptionsDialog
{
    private static readonly string[] ScopeLabels = ["This terminal", "Screen: one by one", "Screen: all at once"];
    private static readonly string[] ProfileLabels = ["Quick · 10 s", "Standard · 30 s", "Soak · 60 s"];
    private static readonly string[] PlacementLabels = ["In each terminal", "In one terminal (focused)"];

    // Null when cancelled.
    internal static Task<BenchOptions?> ShowAsync(Window owner, TerminalTheme theme, BenchOptions current)
    {
        var host = AlDialogHost.For(owner);
        var text = Brush.Parse(theme.Text);
        var muted = Brush.Parse(theme.Muted);
        var scope = Choice("BenchScope", "Benchmark scope", ScopeLabels, (int)current.Scope);
        var profile = Choice("BenchProfile", "Benchmark profile", ProfileLabels, (int)current.Profile);
        var placement = Choice("BenchPlacement", "Report placement", PlacementLabels, (int)current.Placement);
        var hint = new TextBlock { Foreground = muted, FontSize = 11, TextWrapping = TextWrapping.Wrap,
            Text = "The benchmark types commands into the chosen terminals. The report is printed there as text." };
        void Sync()
        {
            placement.IsEnabled = scope.SelectedIndex != (int)BenchScope.ThisTerminal;
            if (!placement.IsEnabled) placement.SelectedIndex = (int)BenchReportPlacement.EachTerminal;
        }
        scope.SelectionChanged += (_, _) => Sync();
        Sync();

        var cancel = WorkspaceButtonStyle.CreateThemed("Cancel", WorkspaceButtonVariant.Secondary, theme);
        var start = WorkspaceButtonStyle.CreateThemed("Start", WorkspaceButtonVariant.Primary, theme);
        cancel.IsCancel = true;
        start.IsDefault = true;
        cancel.MinWidth = start.MinWidth = 72;
        var form = new Grid
        {
            RowSpacing = 6, ColumnSpacing = 10,
            ColumnDefinitions = { new ColumnDefinition(GridLength.Auto), new ColumnDefinition(GridLength.Star) },
            RowDefinitions = { new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto), new RowDefinition(GridLength.Auto) }
        };
        AddRow(form, 0, "Scope", scope, text);
        AddRow(form, 1, "Profile", profile, text);
        AddRow(form, 2, "Report", placement, text);
        var window = new Window
        {
            Title = "Dev · Benchmark", Width = 400, SizeToContent = SizeToContent.Height, CanResize = false,
            ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Brush.Parse(theme.Surface),
            Content = new StackPanel
            {
                Margin = new Thickness(14), Spacing = 10,
                Children =
                {
                    form, hint,
                    new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, Orientation = Orientation.Horizontal,
                        Spacing = 8, Children = { cancel, start } }
                }
            }
        };
        BenchOptions? Chosen() => scope.SelectedIndex < 0 || profile.SelectedIndex < 0 || placement.SelectedIndex < 0 ? null
            : new BenchOptions((BenchScope)scope.SelectedIndex, (BenchProfile)profile.SelectedIndex,
                (BenchReportPlacement)placement.SelectedIndex).Normalized;
        cancel.Click += (_, _) => host.Close(window);
        start.Click += (_, _) => { if (Chosen() is { } options) host.Close(window, options); };
        return host.ShowAsync<BenchOptions?>(window, theme, () => scope.Focus(), keyDown: e =>
        {
            // The host leaves Enter to a focused ComboBox; with its list closed it starts the run instead.
            if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None || e.Source is not ComboBox { IsDropDownOpen: false }) return;
            if (Chosen() is not { } options) return;
            e.Handled = true;
            host.Close(window, options);
        });
    }

    private static ComboBox Choice(string name, string label, string[] items, int selected)
    {
        var box = new ComboBox
        {
            Name = name, ItemsSource = items, SelectedIndex = Math.Clamp(selected, 0, items.Length - 1),
            HorizontalAlignment = HorizontalAlignment.Stretch, CornerRadius = new CornerRadius(0),
            MinHeight = 26, Padding = new Thickness(8, 3), FontSize = WorkspaceStyle.FontSize
        };
        AutomationProperties.SetName(box, label);
        return box;
    }

    private static void AddRow(Grid grid, int row, string label, ComboBox box, IBrush foreground)
    {
        var caption = new TextBlock { Text = label, Foreground = foreground, FontSize = WorkspaceStyle.FontSize,
            VerticalAlignment = VerticalAlignment.Center };
        Grid.SetRow(caption, row);
        Grid.SetRow(box, row);
        Grid.SetColumn(box, 1);
        grid.Children.Add(caption);
        grid.Children.Add(box);
    }
}
