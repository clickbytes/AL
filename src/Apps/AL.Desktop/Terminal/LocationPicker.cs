using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace AL.Desktop;

internal sealed record ScreenLocation(LocationHit Hit, string Target)
{
    internal static IReadOnlyList<ScreenLocation> Collect(IReadOnlyList<LocationHit> hits)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var results = new List<ScreenLocation>();
        foreach (var hit in hits)
        {
            var target = hit.Link is { } link ? TerminalView.Decide(link)?.Target : hit.Location?.Display;
            if (target is not null && seen.Add(target)) results.Add(new(hit, target));
        }
        return results;
    }

    public override string ToString() => Target;
}

internal sealed record LocationChoice(ScreenLocation Item, bool Copy);

/// <summary>A snapshot of one viewport. New output cannot change the destination under the cursor.</summary>
internal static class LocationPicker
{
    internal static Task<LocationChoice?> ChooseAsync(TerminalWindow owner, IReadOnlyList<ScreenLocation> items,
        string? pathBlocker)
    {
        var query = new TextBox { Name = "LocationFilter", Watermark = "Filter links and paths…" };
        AutomationProperties.SetName(query, "Filter locations");
        var list = new ListBox
        {
            Name = "ScreenLocations", Height = Math.Clamp(owner.ClientSize.Height - 250, 96, 330),
            ItemTemplate = new FuncDataTemplate<ScreenLocation>((entry, _) => entry is null ? new TextBlock() : Row(entry))
        };
        AutomationProperties.SetName(list, "Locations on screen");
        var detail = new TextBlock { TextWrapping = TextWrapping.Wrap, MaxHeight = 68, TextTrimming = TextTrimming.CharacterEllipsis };
        var cancel = WorkspaceButtonStyle.CreateAction("Cancel", WorkspaceButtonVariant.Secondary);
        var copy = WorkspaceButtonStyle.CreateAction("Copy", WorkspaceButtonVariant.Secondary);
        var open = WorkspaceButtonStyle.CreateAction("Open", WorkspaceButtonVariant.Primary);
        cancel.IsCancel = true;
        open.IsDefault = true;
        var dialog = new Window
        {
            Title = "Find locations on screen", Width = 620, SizeToContent = SizeToContent.Height,
            Content = new StackPanel
            {
                Margin = new Thickness(16), Spacing = 10, Children =
                {
                    query, list, detail,
                    new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                        Spacing = 8, Children = { cancel, copy, open } }
                }
            }
        };
        void Update()
        {
            var row = list.SelectedItem as ScreenLocation;
            var blocked = row?.Hit.Location is null ? null : pathBlocker;
            detail.Text = blocked ?? row?.Target ?? "No matching locations.";
            open.IsEnabled = row is not null && blocked is null;
            copy.IsEnabled = row is not null;
        }
        void Filter()
        {
            var filter = query.Text?.Trim() ?? "";
            var matches = items.Where(row => row.Target.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToArray();
            list.SelectedIndex = -1;
            list.ItemsSource = matches;
            if (matches.Length > 0) list.SelectedIndex = 0;
            Update();
        }
        void Finish(bool copying)
        {
            if (list.SelectedItem is ScreenLocation row && (copying || open.IsEnabled))
                owner.CloseAlDialog(dialog, new LocationChoice(row, copying));
        }
        void Keys(KeyEventArgs e)
        {
            if (!query.IsKeyboardFocusWithin || e.Key is not (Key.Up or Key.Down) || list.ItemCount == 0) return;
            e.Handled = true;
            var delta = e.Key == Key.Up ? -1 : 1;
            list.SelectedIndex = (list.SelectedIndex + delta + list.ItemCount) % list.ItemCount;
            list.ScrollIntoView(list.SelectedIndex);
        }
        query.TextChanging += (_, _) => Filter();
        list.SelectionChanged += (_, _) => Update();
        list.DoubleTapped += (_, e) =>
        {
            if (e.Source is Visual source && source.FindAncestorOfType<ListBoxItem>(true) is not null) Finish(false);
        };
        cancel.Click += (_, _) => owner.CloseAlDialog(dialog);
        copy.Click += (_, _) => Finish(true);
        open.Click += (_, _) => Finish(false);
        Filter();
        return owner.ShowAlDialogAsync<LocationChoice?>(dialog, () => query.Focus(), Keys);
    }

    private static Control Row(ScreenLocation entry)
    {
        var label = entry.Hit.Link is not null ? "Link" : entry.Hit.Location?.Line is not null ? "Source" : "Path";
        var kind = new TextBlock { Text = label, Width = 64, Opacity = 0.75 };
        DockPanel.SetDock(kind, Dock.Left);
        var text = new TextBlock { Text = entry.Target, TextTrimming = TextTrimming.CharacterEllipsis };
        var panel = new DockPanel { Children = { kind, text } };
        ToolTip.SetTip(panel, entry.Target);
        return panel;
    }
}
