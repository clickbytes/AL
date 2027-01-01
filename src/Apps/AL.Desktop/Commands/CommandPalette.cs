using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed class CommandPalette : Border
{
    private readonly TextBox search = new() { Name = "PaletteInput", Watermark = "Find a command or session", FontSize = 13, MinHeight = 0, Height = 28, Padding = new Thickness(8, 3) };
    private readonly ListBox results = new() { Name = "PaletteResults", MaxHeight = 374, SelectionMode = SelectionMode.Single };
    private readonly ScrollEdgeShadows resultEdges;
    private readonly TextBlock empty = new() { Text = "No matching commands", Margin = new Thickness(8), Name = "PaletteEmpty" };
    private readonly PaletteState state = new();
    internal bool IsRunning => state.IsRunning;
    // The rows of the results, without the group headings between them.
    private readonly List<ListBoxItem> rows = [];
    private readonly SolidColorBrush secondary = new();
    private readonly SolidColorBrush hover = new();
    private IBrush selection = Brushes.Transparent;
    private readonly OverlaySurface card;
    private readonly Dictionary<PaletteCategory, SolidColorBrush> stripes =
        Enum.GetValues<PaletteCategory>().ToDictionary(category => category, _ => new SolidColorBrush());
    public event Action? Dismissed;
    /// <summary>The chosen command did not run, because the window changed while the palette was open.</summary>
    internal event Action? Outdated;

    public CommandPalette()
    {
        IsVisible = false;
        Background = Brush.Parse("#66000000");
        resultEdges = new ScrollEdgeShadows(results);
        card = new OverlaySurface
        {
            MaxWidth = 520, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(8, 28, 8, 0), CornerRadius = new CornerRadius(0),
            BorderThickness = new Thickness(1),
            BorderBrush = Brush.Parse("#45505D"), Padding = new Thickness(0),
            Child = new StackPanel { Spacing = 0, Children = { search, resultEdges, empty } }
        };
        Child = card;
        SizeChanged += (_, e) => results.MaxHeight = Math.Min(374, e.NewSize.Height * 0.55);
        search.CornerRadius = new CornerRadius(0);
        search.BorderThickness = new Thickness(0, 0, 0, 1);
        results.SelectionChanged += (_, e) =>
        {
            foreach (var row in e.RemovedItems.OfType<ListBoxItem>()) row.ClearValue(BackgroundProperty);
            foreach (var row in e.AddedItems.OfType<ListBoxItem>()) row.Background = selection;
        };
        search.TextChanged += (_, _) => Filter();
        PointerPressed += (_, e) => { if (e.Source == this) Dismiss(); };
    }

    public void SetColors(IBrush surface, IBrush border, IBrush text, IBrush foregroundAccent, IBrush selected)
    {
        selection = selected;
        var panel = (Border)Child!;
        panel.Background = surface; panel.BorderBrush = border;
        search.Foreground = text;
        results.Background = surface; results.Foreground = text;
        empty.Foreground = text; search.BorderBrush = foregroundAccent;
        results.Resources["SystemControlHighlightListLowBrush"] = hover;
        results.Resources["SystemControlHighlightListMediumBrush"] = hover;
        foreach (var strength in new[] { "Low", "Medium", "High" })
            results.Resources["SystemControlHighlightListAccent" + strength + "Brush"] = selection;
    }

    internal void ApplyTheme(ThemeColors colors)
    {
        secondary.Color = colors.Secondary;
        hover.Color = colors.Hover;
        foreach (var (category, brush) in stripes)
            brush.Color = colors.Stripe(PaletteStripe.Color(category));
    }

    internal void ApplyAppearance(ResolvedAppearance appearance)
    {
        ArgumentNullException.ThrowIfNull(appearance);
        var roles = appearance.Roles;
        var surface = Brush.Parse(roles.OverlayBackground);
        var border = Brush.Parse(roles.OverlayBorder);
        var text = Brush.Parse(roles.Text);
        secondary.Color = Color.Parse(roles.Metadata);
        card.Background = surface;
        card.BorderBrush = border;
        card.SetElevation(appearance);
        resultEdges.SetAppearance(appearance);
        search.Foreground = results.Foreground = empty.Foreground = text;
        search.Background = results.Background = surface;
        search.BorderBrush = border;
    }

    public void Open(IEnumerable<WorkspaceCommand> items) => OpenSearch(items, "");

    internal void OpenSearch(IEnumerable<WorkspaceCommand> items, string query)
    {
        if (!state.Open(items)) return;
        search.Text = query;
        Filter();
        IsVisible = true;
        search.Focus();
        if (query.Length > 0) search.SelectAll();
    }

    private void Filter()
    {
        if (!state.Filter(search.Text)) return;
        var filtered = state.Results;
        results.Items.Clear();
        rows.Clear();
        for (var index = 0; index < filtered.Length; index++)
        {
            if (state.Headings[index] is { } heading) results.Items.Add(CreateHeading(heading));
            var command = filtered[index];
            var row = CreateRow(command);
            row.Tapped += async (_, _) => await RunAsync(command);
            rows.Add(row);
            results.Items.Add(row);
        }
        empty.IsVisible = filtered.Length == 0;
        results.IsVisible = resultEdges.IsVisible = filtered.Length > 0;
        results.SelectedItem = rows.FirstOrDefault();
        if (filtered.Length > 0) results.ScrollIntoView(0);
        resultEdges.Refresh();
    }

    private ListBoxItem CreateHeading(string text)
    {
        var label = RowText(text);
        label.Foreground = secondary;
        label.FontSize = WorkspaceStyle.FontSize - 1;
        return new ListBoxItem
        {
            Name = "PaletteGroup", Content = label, MinHeight = 0, Padding = new Thickness(8, 4),
            IsEnabled = false, Focusable = false
        };
    }

    private ListBoxItem CreateRow(WorkspaceCommand command)
    {
        var description = command.UnavailableReason ?? command.Target;
        var title = RowText(command.Title);
        title.Name = "PaletteResultTitle";
        var center = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { title } };
        if (description.Length > 0)
        {
            var details = RowText(command.UnavailableReason is null ? description : $"Unavailable · {description}");
            details.Name = command.UnavailableReason is null ? "PaletteResultTarget" : "PaletteResultUnavailable";
            details.FontSize = WorkspaceStyle.FontSize - 1;
            details.Foreground = secondary;
            center.Children.Add(details);
        }

        // The native preview probe finds the category via this border and its text child.
        var category = new Border
        {
            Name = "PaletteResultCategory", VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(10, 0, 0, 0),
            Child = new TextBlock
            {
                Text = command.Category.ToString(), FontSize = WorkspaceStyle.FontSize - 1, Foreground = secondary
            }
        };
        var hint = RowText(command.Shortcut);
        hint.Name = "PaletteResultShortcut";
        hint.Foreground = secondary;
        hint.TextAlignment = TextAlignment.Right;
        var icon = WorkspaceStyle.Icon(CommandIcon(command));
        icon.Margin = new Thickness(0, 0, 8, 0);
        var stripe = new Border
        {
            Name = "PaletteCategoryStripe", Width = 3, Margin = new Thickness(0, 2, 8, 2),
            Background = stripes[command.Category], IsHitTestVisible = false
        };
        // Reserve both trailing columns even when a command has no shortcut.
        var content = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,68,108") };
        foreach (var item in new Control[] { stripe, icon, center, category, hint })
        {
            Grid.SetColumn(item, content.Children.Count);
            content.Children.Add(item);
        }
        var row = new ListBoxItem
        {
            Name = "PaletteResult", MinHeight = WorkspaceStyle.RowHeight, Padding = new Thickness(0, 3, 8, 3),
            FontSize = WorkspaceStyle.FontSize, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Foreground = command.UnavailableReason is null ? results.Foreground : secondary,
            Content = content
        };
        var accessibleName = string.Join(" · ", new[]
        {
            command.Title, command.Category.ToString(), command.Target, command.UnavailableReason ?? "", command.Shortcut
        }.Where(value => value.Length > 0));
        AutomationProperties.SetName(row, accessibleName);
        ToolTip.SetTip(row, accessibleName);
        return row;
    }

    private static TextBlock RowText(string text) => new()
    {
        Text = text, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center
    };

    internal static WorkspaceIcon CommandIcon(WorkspaceCommand command)
    {
        var id = command.Id?.ToUpperInvariant();
        var known = id switch
        {
            "FILES.TERMINAL" => WorkspaceIcon.Terminal,
            "FILES.SPLIT" or "FILES.BOTH" => WorkspaceIcon.SplitRight,
            "FILES.SESSION" => WorkspaceIcon.Sessions,
            "FILES.AGENT" => WorkspaceIcon.Play,
            "FILES.EXPLORER" or "FILES.OPEN" => WorkspaceIcon.FolderOpen,
            "FILES.COPYPATH" => WorkspaceIcon.Copy,
            "FILES.PREVIEW" => WorkspaceIcon.Eye,
            "FILES.EDIT" => WorkspaceIcon.Rename,
            "TERMINAL.LOCATIONS" => WorkspaceIcon.FolderOpen,
            "TERMINAL.PREVIEW" or "TERMINAL.OBSERVEBELOW" => WorkspaceIcon.Eye,
            "SCREEN.CLOSE" or "PANE.CLOSE" or "TOOL.CLOSE" or "WINDOW.CLOSE" => WorkspaceIcon.Close,
            "PANE.BACKGROUND" => WorkspaceIcon.Background,
            "TERMINAL.END" or "BACKGROUND.END" => WorkspaceIcon.Stop,
            "ARCHIVE.DELETE" => WorkspaceIcon.Trash,
            "LAYOUT.RESTORE" => WorkspaceIcon.LayoutRestore,
            "LAYOUT.SAVE" => WorkspaceIcon.Save,
            "SESSION.OPEN" => WorkspaceIcon.Resume,
            "SESSION.BROWSE" => WorkspaceIcon.Sessions,
            "TERMINAL.TAKE" => WorkspaceIcon.Control,
            "TERMINAL.FIND" => WorkspaceIcon.Search,
            "TERMINAL.COPY" => WorkspaceIcon.Copy,
            "TERMINAL.PASTE" => WorkspaceIcon.Clipboard,
            "SESSION.RENAME" or "SCREEN.RENAME" or "PANE.RENAME" or "PROJECT.RENAME" => WorkspaceIcon.Rename,
            "SESSION.NEW" or "SCREEN.NEW" or "PROJECT.CREATE" or "PROJECT.SESSION.CREATE" or "WINDOW.NEW"
                => WorkspaceIcon.Plus,
            "PANE.SPLIT.RIGHT" or "CONNECTION.SSH.SPLIT-RIGHT" => WorkspaceIcon.SplitRight,
            "PANE.SPLIT.DOWN" or "CONNECTION.SSH.SPLIT-DOWN" => WorkspaceIcon.SplitDown,
            "PANE.MOVE" or "SCREEN.MOVE" => WorkspaceIcon.Move,
            _ => (WorkspaceIcon?)null
        };
        return known ?? command.Category switch
        {
            PaletteCategory.Project => WorkspaceIcon.FolderOpen,
            PaletteCategory.Session => WorkspaceIcon.Sidebar,
            PaletteCategory.Screen or PaletteCategory.Window => WorkspaceIcon.Maximize,
            PaletteCategory.Pane => WorkspaceIcon.Details,
            PaletteCategory.Terminal => WorkspaceIcon.Terminal,
            PaletteCategory.Dev => WorkspaceIcon.Play,
            _ => WorkspaceIcon.ChevronRight
        };
    }

    public async Task HandleAsync(KeyEventArgs e)
    {
        if (e.Key is not (Key.Escape or Key.Enter or Key.Up or Key.Down or Key.Tab)) return;
        e.Handled = true;
        if (e.Key == Key.Escape) { Dismiss(); return; }
        var filtered = state.Results;
        if (filtered.Length == 0) return;
        var selected = results.SelectedItem is ListBoxItem item ? rows.IndexOf(item) : -1;
        if (e.Key == Key.Enter)
        {
            if (selected >= 0) await RunAsync(filtered[selected]);
            return;
        }
        var delta = e.Key is Key.Up || e.Key == Key.Tab && e.KeyModifiers == KeyModifiers.Shift ? -1 : 1;
        var next = (selected + delta + rows.Count) % rows.Count;
        results.SelectedItem = rows[next];
        // The first row brings the heading above it back into view.
        results.ScrollIntoView(next == 0 ? 0 : results.SelectedIndex);
    }

    internal Func<WorkspaceCommand, IDisposable?>? Pending { get; set; }

    private async Task RunAsync(WorkspaceCommand command)
    {
        if (!IsVisible) return;
        var running = state.ExecuteAsync(command, Dismiss, () => Outdated?.Invoke());
        using var indication = running.IsCompleted ? null : Pending?.Invoke(command);
        await running;
    }

    public void Dismiss()
    {
        if (!IsVisible) return;
        IsVisible = false;
        state.Close();
        results.Items.Clear();
        rows.Clear();
        Dismissed?.Invoke();
    }
}
