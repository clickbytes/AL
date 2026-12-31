using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace AL.Desktop;

internal static class OutputDialog
{
    internal static Task<T?> ChooseAsync<T>(TerminalWindow owner, string title, string action, IReadOnlyList<T> rows,
        Func<T, string> detail, string? blocker = null) where T : class
    {
        var list = new ListBox
        {
            Name = "OutputChoices", ItemsSource = rows, SelectedIndex = 0,
            Height = Math.Clamp(rows.Count * 32 + 12, 72, Math.Clamp(owner.ClientSize.Height - 310, 96, 330)),
            ItemTemplate = new FuncDataTemplate<T>((item, _) => new TextBlock
            {
                Text = item?.ToString(), TextTrimming = TextTrimming.CharacterEllipsis
            })
        };
        AutomationProperties.SetName(list, title);
        var description = new SelectableTextBlock
        {
            TextWrapping = TextWrapping.Wrap, MaxHeight = 84, Text = detail(rows[0])
        };
        list.SelectionChanged += (_, _) => description.Text = list.SelectedItem is T item ? detail(item) : "";
        var cancel = WorkspaceButtonStyle.CreateAction("Cancel", WorkspaceButtonVariant.Secondary);
        var accept = WorkspaceButtonStyle.CreateAction(action, WorkspaceButtonVariant.Primary);
        accept.IsEnabled = blocker is null;
        accept.IsDefault = true;
        cancel.IsCancel = true;
        var body = Body(list, description);
        if (blocker is not null) body.Children.Add(new TextBlock { Text = blocker, TextWrapping = TextWrapping.Wrap });
        body.Children.Add(Actions(cancel, accept));
        var dialog = Dialog(title, body);
        void Select()
        {
            if (accept.IsEnabled && list.SelectedItem is T item) owner.CloseAlDialog(dialog, item);
        }
        cancel.Click += (_, _) => owner.CloseAlDialog(dialog);
        accept.Click += (_, _) => Select();
        list.DoubleTapped += (_, e) =>
        {
            if (e.Source is Visual source && source.FindAncestorOfType<ListBoxItem>(true) is not null) Select();
        };
        return owner.ShowAlDialogAsync<T?>(dialog, () =>
        {
            // The dialog host initially focuses Cancel. A ListBox delegates focus to its rows.
            if (list.ContainerFromIndex(list.SelectedIndex)?.Focus() != true) accept.Focus();
        }, e =>
        {
            if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None || !list.IsKeyboardFocusWithin) return;
            e.Handled = true;
            Select();
        });
    }

    internal static Task ShowDifferenceAsync(TerminalWindow owner, string source, OutputDifference result)
    {
        var summary = new TextBlock
        {
            Text = $"{source}\n− {result.Removed} removed    + {result.Added} added", TextWrapping = TextWrapping.Wrap
        };
        var diff = new SelectableTextBlock
        {
            Name = "OutputDifference", Text = result.Text, FontFamily = new FontFamily("Consolas")
        };
        var scroll = new ScrollViewer
        {
            Content = diff, Height = Math.Clamp(owner.ClientSize.Height - 260, 100, 440),
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto
        };
        var close = WorkspaceButtonStyle.CreateAction("Close", WorkspaceButtonVariant.Secondary);
        close.IsCancel = true;
        var dialog = Dialog("Output differences", Body(summary, scroll, Actions(close)));
        close.Click += (_, _) => owner.CloseAlDialog(dialog);
        return owner.ShowAlDialogAsync<object?>(dialog, () => scroll.Focus());
    }

    internal static Window Dialog(string title, Control body) => new()
    {
        Title = title, Width = 620, SizeToContent = SizeToContent.Height, Content = body
    };

    internal static StackPanel Body(params Control[] rows)
    {
        var panel = new StackPanel { Margin = new Thickness(16), Spacing = 10 };
        foreach (var row in rows) panel.Children.Add(row);
        return panel;
    }

    internal static StackPanel Actions(params Button[] buttons)
    {
        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8
        };
        foreach (var button in buttons) panel.Children.Add(button);
        return panel;
    }
}
