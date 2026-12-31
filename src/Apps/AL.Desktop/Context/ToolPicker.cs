using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace AL.Desktop;

internal sealed record ToolChoice(string Title, string Detail, Func<Task> Run);

/// <summary>Filter a fixed snapshot. Release the modal input scope before calling the chosen action.</summary>
internal static class ToolPicker
{
    internal static async Task ShowAsync(TerminalWindow owner, string title, IReadOnlyList<ToolChoice> choices,
        Func<bool> current, string hint = "Filter…", string? initial = null)
    {
        if (!current()) return;
        var filter = new TextBox { Name = "ToolFilter", Watermark = hint, Text = initial ?? "" };
        AutomationProperties.SetName(filter, hint);
        var list = new ListBox
        {
            Name = "ToolChoices", Height = Math.Clamp(owner.ClientSize.Height - 260, 110, 340),
            ItemTemplate = new FuncDataTemplate<ToolChoice>((entry, _) => new TextBlock
            {
                Text = entry?.Title, TextTrimming = TextTrimming.CharacterEllipsis,
                FontFamily = new FontFamily("Consolas"), Margin = new Thickness(4)
            })
        };
        AutomationProperties.SetName(list, title);
        var detail = new TextBlock { TextWrapping = TextWrapping.Wrap, MaxHeight = 65,
            TextTrimming = TextTrimming.CharacterEllipsis };
        var cancel = WorkspaceButtonStyle.CreateAction("Cancel", WorkspaceButtonVariant.Secondary);
        cancel.IsCancel = true;
        var choose = WorkspaceButtonStyle.CreateAction("Select", WorkspaceButtonVariant.Primary);
        choose.IsDefault = true;
        var dialog = new Window
        {
            Title = title, Width = 660, SizeToContent = SizeToContent.Height,
            Content = new StackPanel { Margin = new Thickness(16), Spacing = 10, Children =
            {
                filter, list, detail, new StackPanel { Spacing = 8, Orientation = Orientation.Horizontal,
                    HorizontalAlignment = HorizontalAlignment.Right, Children = { cancel, choose } }
            } }
        };
        void Update()
        {
            choose.IsEnabled = list.SelectedItem is ToolChoice;
            detail.Text = (list.SelectedItem as ToolChoice)?.Detail ?? "No matches.";
        }
        void Filter()
        {
            var term = filter.Text?.Trim() ?? "";
            list.SelectedIndex = -1;
            var matches = choices.Where(x => x.Title.Contains(term, StringComparison.OrdinalIgnoreCase)
                || x.Detail.Contains(term, StringComparison.OrdinalIgnoreCase)).ToArray();
            list.ItemsSource = matches;
            if (matches.Length > 0) list.SelectedIndex = 0;
            Update();
        }
        void Pick()
        {
            if (list.SelectedItem is ToolChoice option) owner.CloseAlDialog(dialog, option);
        }
        void Keys(KeyEventArgs e)
        {
            if (!filter.IsKeyboardFocusWithin || e.Key is not (Key.Up or Key.Down) || list.ItemCount == 0) return;
            e.Handled = true;
            list.SelectedIndex = (list.SelectedIndex + (e.Key == Key.Up ? -1 : 1) + list.ItemCount) % list.ItemCount;
            list.ScrollIntoView(list.SelectedIndex);
        }
        filter.TextChanging += (_, _) => Filter();
        list.SelectionChanged += (_, _) => Update();
        list.DoubleTapped += (_, e) => { if (e.Source is Visual c && c.FindAncestorOfType<ListBoxItem>(true) is not null) Pick(); };
        choose.Click += (_, _) => Pick();
        cancel.Click += (_, _) => owner.CloseAlDialog(dialog);
        Filter();
        var result = await owner.ShowAlDialogAsync<ToolChoice?>(dialog, () => { filter.Focus(); filter.SelectAll(); }, Keys);
        if (result is null) return;
        if (!current()) { owner.Notify(CommandAvailability.Outdated, NoticeSeverity.Warning); return; }
        await result.Run();
    }

    internal static Task InspectAsync(TerminalWindow owner, string title, string text, Color? color = null)
    {
        var close = WorkspaceButtonStyle.CreateAction("Close", WorkspaceButtonVariant.Secondary);
        close.IsCancel = true;
        var copy = WorkspaceButtonStyle.CreateAction("Copy", WorkspaceButtonVariant.Primary);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0), Children = { close, copy } };
        DockPanel.SetDock(buttons, Dock.Bottom);
        var content = new DockPanel { Margin = new Thickness(16), Children = { buttons } };
        if (color is { } swatch)
        {
            var sample = new Border { Background = new SolidColorBrush(swatch), Height = 96, Margin = new Thickness(0, 0, 0, 12) };
            DockPanel.SetDock(sample, Dock.Top);
            content.Children.Add(sample);
        }
        content.Children.Add(new ScrollViewer { Content = new SelectableTextBlock
        {
            Text = text, FontFamily = new FontFamily("Consolas"), TextWrapping = TextWrapping.Wrap,
            Foreground = Brush.Parse(owner.DialogTheme.Text)
        } });
        var dialog = new Window { Title = title, Width = 730, Height = color is null ? 490 : 315, Content = content };
        close.Click += (_, _) => owner.CloseAlDialog(dialog);
        copy.Click += (_, _) => _ = UiCommand.RunAsync(async () =>
        {
            if (owner.Clipboard is not { } clipboard) return;
            await clipboard.SetTextAsync(text);
            copy.Content = "Copied";
        }, "Copy details");
        return owner.ShowAlDialogAsync<bool>(dialog, () => close.Focus());
    }
}
