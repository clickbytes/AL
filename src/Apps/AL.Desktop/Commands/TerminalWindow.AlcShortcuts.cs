using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private ShortcutSelection bindings = ShortcutSelection.Default;
    private readonly List<(Control Control, string Label, string Action)> shortcutHints = [];
    private KeyChord? alcShortcut => bindings[WorkspaceActionIds.CommandConsole];
    private KeyChord? paletteShortcut => bindings[WorkspaceActionIds.CommandPalette];

    private string AlcShortcutText => bindings.Describe(WorkspaceActionIds.CommandConsole);
    private string PaletteShortcutText => bindings.Describe(WorkspaceActionIds.CommandPalette);

    /// <summary>Whether the layout types a character with AltGr and the key. Checks replace it.</summary>
    internal Func<Key, bool> TypesWithAltGr { get; set; } = KeyboardLayout.TypesWithAltGr;

    private bool IsAlcShortcut(KeyEventArgs e) =>
        bindings.Matches(WorkspaceActionIds.CommandConsole, e.Key, e.KeyModifiers);
    private bool IsPaletteShortcut(KeyEventArgs e) =>
        bindings.Matches(WorkspaceActionIds.CommandPalette, e.Key, e.KeyModifiers);

    // A tooltip that names a shortcut follows a change of it.
    private void HintShortcut(Control control, string label, string action)
    {
        shortcutHints.Add((control, label, action));
        ShowHint(control, label, action);
    }

    private void ShowHint(Control control, string label, string action) =>
        ToolTip.SetTip(control, bindings.Text(action) is { Length: > 0 } chord ? $"{label} · {chord}" : label);

    private void ShowShortcutHints()
    {
        foreach (var (control, label, action) in shortcutHints) ShowHint(control, label, action);
        primaryPaneHeader.ShowShortcuts(bindings);
        foreach (var pane in panes.Values) pane.Header.ShowShortcuts(bindings);
    }

    private WorkspaceCommand WithPaneShortcut(WorkspaceCommand command) =>
        command.Id is { } id && ShortcutCatalog.Find(id, command.Variant) is { } action
            ? command with { Shortcut = bindings.Text(action.Key) } : command;

    // False leaves the key to the program. Nothing is awaited before it.
    private async Task<bool> TryPaneShortcut(KeyEventArgs e)
    {
        if (search.IsVisible || !WorkspaceShortcuts.TryPaneAction(bindings, e.Key, e.KeyModifiers, TypesWithAltGr,
            out var action)) return false;
        // The history is a page like AL Home, so its shortcut also works from another page.
        if (tools.IsVisible && action.Id != WorkspaceActionIds.AgentHistory) return false;
        if (action.Id is WorkspaceActionIds.PaneFocus or WorkspaceActionIds.PaneResize) return TryArrowAction(action);
        if (action.Id == WorkspaceActionIds.ScrollBottom)
        {
            ActiveTerminal.ScrollToBottom();
            return true;
        }
        if (!CommandsAvailable) return false;
        var command = Commands().FirstOrDefault(c => c.Id == action.Id && c.Variant == action.Variant);
        if (command is null) return false;
        if (command.UnavailableReason is { } reason) Notify(reason, NoticeSeverity.Warning);
        else await command.Execute();
        return true;
    }

    // Without a pane or a split in that direction the arrows belong to the program.
    private bool TryArrowAction(ShortcutAction action)
    {
        if (!CommandsAvailable || ActiveLayout is not { } layout || displayedTab is not Guid screen ||
            !Enum.TryParse<PaneDirection>(action.Variant, ignoreCase: true, out var direction)) return false;
        if (action.Id == WorkspaceActionIds.PaneFocus)
        {
            if (layout.DirectionalNeighbor(layout.ActivePaneId, direction) is not { } next) return false;
            FocusPane(next.PaneId);
            return true;
        }
        if (paneZoom.IsZoomed(screen, layout.ActivePaneId) ||
            !layout.TryResizeToward(layout.ActivePaneId, direction, WorkspaceLayout.ResizeStep, out var resized)) return false;
        ShowPaneLayout(resized);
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
        ShowShortcutHints();
        RefreshSettingsView();
        var chosen = original;
        var actions = ShortcutCatalog.Actions.Where(action => action.Editable).ToArray();
        var filter = new TextBox { Name = "ShortcutFilter", Watermark = "Find action or shortcut" };
        var rows = new StackPanel { Spacing = 6 };
        var chords = new TextBlock[actions.Length];
        var recordButtons = new Button[actions.Length];
        var disableButtons = new Button[actions.Length];
        for (var i = 0; i < actions.Length; i++)
        {
            var key = actions[i].Key;
            var label = Label(actions[i].Title, 13, Text);
            label.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
            chords[i] = Label(chosen.Describe(key), 13, Text);
            chords[i].Name = $"ShortcutChord_{key}";
            chords[i].Margin = new Thickness(8, 0);
            chords[i].VerticalAlignment = VerticalAlignment.Center;
            recordButtons[i] = ActionButton("Record");
            recordButtons[i].Name = $"RecordShortcut_{key}";
            AutomationProperties.SetName(recordButtons[i], $"Record {actions[i].Title}");
            disableButtons[i] = ActionButton("Disable");
            disableButtons[i].Name = $"DisableShortcut_{key}";
            AutomationProperties.SetName(disableButtons[i], $"Disable {actions[i].Title}");
            var row = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto,Auto"),
                Children = { label, chords[i], recordButtons[i], disableButtons[i] }
            };
            Grid.SetColumn(chords[i], 1);
            Grid.SetColumn(recordButtons[i], 2);
            Grid.SetColumn(disableButtons[i], 3);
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
            Width = 520,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            RequestedThemeVariant = RequestedThemeVariant,
            Background = Surface,
            Content = dialogContent
        };
        int? recordingAction = null;
        void Filter()
        {
            var query = filter.Text?.Trim() ?? "";
            for (var i = 0; i < actions.Length; i++)
                rows.Children[i].IsVisible = $"{actions[i].Title} {chosen.Describe(actions[i].Key)}"
                    .Contains(query, StringComparison.OrdinalIgnoreCase);
        }
        void CheckSelection()
        {
            for (var i = 0; i < actions.Length; i++) chords[i].Text = chosen.Describe(actions[i].Key);
            warning.Text = chosen.Conflict;
            warning.IsVisible = chosen.HasConflict;
            apply.IsEnabled = chosen.IsValid;
        }
        CheckSelection();
        filter.TextChanged += (_, _) => Filter();
        reset.Click += (_, _) =>
        {
            filter.Text = "";
            recordingAction = null;
            chosen = ShortcutSelection.Default;
            CheckSelection();
        };
        cancel.Click += (_, _) => CloseAlDialog(dialog, false);
        apply.Click += (_, _) => { if (apply.IsEnabled) CloseAlDialog(dialog, true); };
        for (var i = 0; i < actions.Length; i++)
        {
            var actionIndex = i;
            disableButtons[i].Click += (_, _) =>
            {
                recordingAction = null;
                chosen = chosen.With(actions[actionIndex].Key, null);
                CheckSelection();
            };
            recordButtons[i].Click += (_, _) =>
            {
                recordingAction = actionIndex;
                warning.Text = $"Press a shortcut for {actions[actionIndex].Title}. " +
                    $"Press {new KeyChord(Key.Escape)} or {new KeyChord(Key.Back, KeyModifiers.Control)} to cancel recording.";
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
            e.Handled = true;
            var chord = new KeyChord(e.Key, e.KeyModifiers);
            if (!chord.IsAssignable)
            {
                warning.Text = "Use Ctrl or Alt with a key, or a function key.";
                warning.IsVisible = true;
                return;
            }
            chosen = chosen.With(actions[actionIndex].Key, chord);
            recordingAction = null;
            CheckSelection();
        }
        if (!await ShowAlDialogAsync<bool>(dialog, () => filter.Focus(), RecordKey) || closing || chosen.HasConflict)
            return;
        CommitDesktopPreferences(current => chosen.ApplyChanges(original, current));
    }
}
