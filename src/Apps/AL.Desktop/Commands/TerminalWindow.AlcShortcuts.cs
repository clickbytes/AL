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
        if (command.Id is null) return command;
        var index = Array.FindIndex(ShortcutSelection.Actions, action =>
            action.Id == command.Id && action.Variant == command.Variant);
        if (index < 0) return command;
        var shortcut = bindings.Keys[index] is Key key ? ShortcutSelection.DescribeFor(index, key) : "";
        return command with { Shortcut = shortcut };
    }

    private async Task<bool> TryPaneShortcut(KeyEventArgs e)
    {
        if (search.IsVisible ||
            !WorkspaceShortcuts.TryPaneAction(bindings, e.Key, e.KeyModifiers, out var index)) return false;
        // The history is a page like AL Home, so its shortcut also works from another page.
        if (tools.IsVisible && ShortcutSelection.Actions[index].Id != WorkspaceActionIds.AgentHistory) return false;
        if (!CommandsAvailable && index != 14) return false;
        if (index == 14)
        {
            ActiveTerminal.ScrollToBottom();
            return true;
        }
        var action = ShortcutSelection.Actions[index];
        var command = Commands().FirstOrDefault(c => c.Id == action.Id && c.Variant == action.Variant);
        if (command is null) return false;
        if (command.UnavailableReason is { } reason) Notify(reason, NoticeSeverity.Warning);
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
        var recordButtons = new Button[keys.Length];
        for (var i = 0; i < keys.Length; i++)
        {
            var title = ShortcutSelection.Actions[i].Name;
            var name = i switch { 0 => "AlcShortcutChoices", 1 => "PaletteShortcutChoices", _ => $"PaneShortcut{i}" };
            choices[i] = ShortcutChoices(name, title, keys[i], i);
            choices[i].MinWidth = 160;
            recordButtons[i] = ActionButton("Record");
            recordButtons[i].Name = $"RecordShortcut{i}";
            var label = Label(title, 13, Text);
            label.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), Children = { label, choices[i], recordButtons[i] } };
            Grid.SetColumn(choices[i], 1);
            Grid.SetColumn(recordButtons[i], 2);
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
        var apply = ActionButton("Apply", WorkspaceButtonVariant.Primary);
        apply.Name = "ApplyAlcShortcuts";
        apply.IsDefault = true;
        var dialogContent = new StackPanel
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
        };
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
            Content = dialogContent
        };
        ShortcutSelection? Selection() => ShortcutSelection.FromIndices(choices.Select(c => c.SelectedIndex).ToArray());
        int? recordingAction = null;
        void Filter()
        {
            var query = filter.Text?.Trim() ?? "";
            for (var i = 0; i < choices.Length; i++)
            {
                var selectedKey = choices[i].SelectedIndex >= 0
                    ? DesktopPreferences.ShortcutKeys[choices[i].SelectedIndex] : null;
                rows.Children[i].IsVisible = $"{ShortcutSelection.Actions[i].Name} {ShortcutSelection.DescribeFor(i, selectedKey)}"
                    .Contains(query, StringComparison.OrdinalIgnoreCase);
            }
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
        for (var i = 0; i < recordButtons.Length; i++)
        {
            var actionIndex = i;
            recordButtons[i].Click += (_, _) =>
            {
                recordingAction = actionIndex;
                warning.Text = $"Press a shortcut for {ShortcutSelection.Actions[actionIndex].Name}. Press Escape or Ctrl+Backspace to cancel recording.";
                warning.IsVisible = true;
                recordButtons[actionIndex].Focus();
            };
        }
        void RecordKey(KeyEventArgs e)
        {
            if (recordingAction is not int actionIndex) return;
            if (e.Key == Key.Escape || (e.Key == Key.Back && e.KeyModifiers == KeyModifiers.Control))
            { recordingAction = null; e.Handled = true; CheckSelection(); return; }
            if (e.Key is Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or Key.LeftAlt or Key.RightAlt) return;
            var recordedKey = e.Key switch
            {
                Key.Add => Key.OemPlus, Key.Subtract => Key.OemMinus, Key.NumPad0 => Key.D0, _ => e.Key
            };
            var required = ShortcutSelection.IsTerminalTextAction(actionIndex) ? KeyModifiers.Control : ShortcutModifiers;
            var shiftedPlus = actionIndex == 8 && recordedKey == Key.OemPlus &&
                e.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift);
            if ((e.KeyModifiers != required && !shiftedPlus) || ShortcutSelection.IndexOf(recordedKey) < 0)
            {
                warning.Text = $"Use {ShortcutSelection.DescribeFor(actionIndex, e.Key)} with the required modifiers.";
                warning.IsVisible = true;
                e.Handled = true;
                return;
            }
            choices[actionIndex].SelectedIndex = ShortcutSelection.IndexOf(recordedKey);
            recordingAction = null;
            e.Handled = true;
            CheckSelection();
        }
        if (!await ShowAlDialogAsync<bool>(dialog, () => filter.Focus(), RecordKey) || closing ||
            Selection() is not { HasConflict: false } chosen) return;
        if (CommitDesktopPreferences(current => chosen.ApplyChanges(original, current)) is { } committed)
        {
            foreach (var window in PreferenceWindows()) window.RefreshInputPreferences(committed);
            if (Application.Current?.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime lifetime)
                foreach (var paneWindow in lifetime.Windows.OfType<PaneWorkspaceWindow>()) paneWindow.RefreshInputPreferences(committed);
        }
    }

    private static ComboBox ShortcutChoices(string name, string label, Key? selected, int actionIndex)
    {
        var choices = new ComboBox
        {
            Name = name,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = DesktopPreferences.ShortcutKeys.Select(key => ShortcutSelection.DescribeFor(actionIndex, key)).ToArray(),
            SelectedIndex = ShortcutSelection.IndexOf(selected)
        };
        AutomationProperties.SetName(choices, label);
        return choices;
    }
}
