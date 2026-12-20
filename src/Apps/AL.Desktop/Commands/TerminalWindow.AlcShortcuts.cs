using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private const KeyModifiers ShortcutModifiers = KeyModifiers.Control | KeyModifiers.Shift;
    private ShortcutSelection bindings = ShortcutSelection.From(DesktopPreferences.Default);
    private Key? alcShortcut => bindings.Commands;
    private Key? paletteShortcut => bindings.Palette;

    private string AlcShortcutText => ShortcutText(alcShortcut);
    private string PaletteShortcutText => ShortcutText(paletteShortcut);

    private bool IsAlcShortcut(KeyEventArgs e) => MatchesShortcut(alcShortcut, e);
    private bool IsPaletteShortcut(KeyEventArgs e) => MatchesShortcut(paletteShortcut, e);

    private static bool MatchesShortcut(Key? key, KeyEventArgs e) =>
        key == e.Key && e.KeyModifiers == ShortcutModifiers;

    private static string ShortcutText(Key? key) => ShortcutSelection.Describe(key);

    private WorkspaceCommand WithPaneShortcut(WorkspaceCommand command)
    {
        if (command.Category != PaletteCategory.Pane || command.Id is null) return command;
        var index = Array.FindIndex(ShortcutSelection.Actions, action =>
            action.Id == command.Id && action.Variant == command.Variant);
        return index >= 0 && bindings.Keys[index] is Key key
            ? command with { Shortcut = ShortcutText(key) } : command;
    }

    private async Task<bool> TryPaneShortcut(KeyEventArgs e)
    {
        if (search.IsVisible || tools.IsVisible || !CommandsAvailable ||
            !WorkspaceShortcuts.TryPaneAction(bindings, e.Key, e.KeyModifiers, out var index)) return false;
        var action = ShortcutSelection.Actions[index];
        var command = Commands().FirstOrDefault(c => c.Id == action.Id && c.Variant == action.Variant);
        if (command is null) return false;
        if (command.UnavailableReason is { } reason) controller.SetMessage(reason);
        else await command.Execute();
        return true;
    }

    private async Task ChooseAlcShortcutsAsync()
    {
        if (closing) return;
        if (settings.ReadShortcuts() is not { } original)
        {
            ShowPreferenceNotice();
            return;
        }
        bindings = original;
        refreshCommandFinder?.Invoke();
        RefreshSettingsView();
        var keys = original.Keys;
        var filter = new TextBox { Name = "ShortcutFilter", Watermark = "Find action or shortcut" };
        var rows = new StackPanel { Spacing = 6 };
        var choices = new ComboBox[keys.Length];
        for (var i = 0; i < keys.Length; i++)
        {
            var title = ShortcutSelection.Actions[i].Name;
            var name = i switch { 0 => "AlcShortcutChoices", 1 => "PaletteShortcutChoices", _ => $"PaneShortcut{i}" };
            choices[i] = ShortcutChoices(name, title, keys[i]);
            choices[i].MinWidth = 160;
            var label = Label(title, 13, Text);
            label.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Children = { label, choices[i] } };
            Grid.SetColumn(choices[i], 1);
            rows.Children.Add(row);
        }
        var reset = ActionButton("Reset keyboard");
        reset.Name = "ResetKeyboard";
        var warning = Label("Choose different shortcuts.", 12, Text);
        warning.IsVisible = false;
        warning.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        AutomationProperties.SetLiveSetting(warning, AutomationLiveSetting.Polite);
        var cancel = ActionButton("Cancel");
        cancel.IsCancel = true;
        var apply = ActionButton("Apply");
        apply.Name = "ApplyAlcShortcuts";
        apply.IsDefault = true;
        var dialog = new Window
        {
            Title = "Keyboard shortcuts",
            Width = 440,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            RequestedThemeVariant = RequestedThemeVariant,
            Background = Surface,
            Content = new StackPanel
            {
                Margin = new Thickness(16), Spacing = 8,
                Children =
                {
                    filter, rows,
                    warning,
                    new WrapPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        ItemSpacing = 8, LineSpacing = 4,
                        Children = { reset, cancel, apply }
                    }
                }
            }
        };
        ShortcutSelection? Selection() => ShortcutSelection.FromIndices(choices.Select(c => c.SelectedIndex).ToArray());
        void Filter()
        {
            var query = filter.Text?.Trim() ?? "";
            for (var i = 0; i < choices.Length; i++)
                rows.Children[i].IsVisible = $"{ShortcutSelection.Actions[i].Name} {choices[i].SelectedItem}"
                    .Contains(query, StringComparison.OrdinalIgnoreCase);
        }
        void CheckSelection()
        {
            var selected = Selection();
            warning.Text = selected?.Conflict;
            warning.IsVisible = selected is { HasConflict: true };
            apply.IsEnabled = selected is { IsValid: true };
        }
        CheckSelection();
        filter.TextChanged += (_, _) => Filter();
        foreach (var choice in choices) choice.SelectionChanged += (_, _) => CheckSelection();
        reset.Click += (_, _) =>
        {
            filter.Text = "";
            var defaults = ShortcutSelection.From(DesktopPreferences.Default).Keys;
            for (var i = 0; i < choices.Length; i++) choices[i].SelectedIndex = ShortcutSelection.IndexOf(defaults[i]);
        };
        cancel.Click += (_, _) => CloseAlDialog(dialog, false);
        apply.Click += (_, _) => { if (apply.IsEnabled) CloseAlDialog(dialog, true); };
        if (!await ShowAlDialogAsync<bool>(dialog, () => filter.Focus()) || closing ||
            Selection() is not { HasConflict: false } chosen) return;
        if (CommitDesktopPreferences(current => chosen.ApplyChanges(original, current)) is { } committed)
        {
            bindings = ShortcutSelection.From(committed);
            refreshCommandFinder?.Invoke();
            RefreshSettingsView();
        }
    }

    private static ComboBox ShortcutChoices(string name, string label, Key? selected)
    {
        var choices = new ComboBox
        {
            Name = name,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = DesktopPreferences.ShortcutKeys.Select(ShortcutText).ToArray(),
            SelectedIndex = ShortcutSelection.IndexOf(selected)
        };
        AutomationProperties.SetName(choices, label);
        return choices;
    }
}
