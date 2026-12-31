using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private ShortcutSelection bindings = ShortcutSelection.Default;
    private readonly List<(Control Control, string Label, string Action)> shortcutHints = [];
    private KeyChord? alcShortcut => bindings[WorkspaceActionIds.CommandConsole];
    private KeyChord? paletteShortcut => bindings[WorkspaceActionIds.CommandPalette];

    private string PaletteShortcutText => bindings.Describe(WorkspaceActionIds.CommandPalette);

    /// <summary>Whether the layout types a character with AltGr and the key. Checks replace it.</summary>
    internal Func<Key, bool, bool> TypesWithAltGr { get; set; } = KeyboardLayout.TypesWithAltGr;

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
        if (search.IsVisible || !WorkspaceShortcuts.TryPaneAction(bindings, e.Key, e.KeyModifiers,
            out var action)) return false;
        // Page shortcuts also work from another page.
        if (tools.IsVisible && action.Id is not (WorkspaceActionIds.AgentHistory or WorkspaceActionIds.Files or
            WorkspaceActionIds.AskAssistant)) return false;
        if (action.Id == WorkspaceActionIds.Files && tools.Current == FilesPage)
        {
            tools.Leave();
            return true;
        }
        if (action.Id is WorkspaceActionIds.PaneFocus or WorkspaceActionIds.PaneCycle or WorkspaceActionIds.PaneResize)
            return TryPaneNavigation(action);
        if (action.Id == WorkspaceActionIds.ScrollBottom)
        {
            ActiveTerminal.ScrollToBottom();
            return true;
        }
        if (!CommandsAvailable) return false;
        if (action.Id == WorkspaceActionIds.SpeechToText)
        {
            await TranscribeAsync(startImmediately: true, fromShortcut: true);
            return true;
        }
        var command = Commands().FirstOrDefault(c => c.Id == action.Id && c.Variant == action.Variant);
        if (command is null) return false;
        if (command.UnavailableReason is { } reason) Notify(reason, NoticeSeverity.Warning);
        else await command.Execute();
        return true;
    }

    // Without a pane or a split in that direction the arrows belong to the program.
    private bool TryPaneNavigation(ShortcutAction action)
    {
        if (!CommandsAvailable || ActiveLayout is not { } layout || displayedTab is not Guid screen) return false;
        if (action.Id == WorkspaceActionIds.PaneCycle)
        {
            if (VisiblePaneTree is not { } root ||
                VisiblePanes.Cycle(root, layout.ActivePaneId, action.Variant == "previous") is not Guid id) return false;
            FocusPane(id);
            return true;
        }
        if (!Enum.TryParse<PaneDirection>(action.Variant, ignoreCase: true, out var direction)) return false;
        if (action.Id == WorkspaceActionIds.PaneFocus)
        {
            if (VisiblePaneTree is not { } root ||
                PaneGeometry.FindNeighbor(root, layout.ActivePaneId, direction) is not { } next) return false;
            FocusPane(next.PaneId);
            return true;
        }
        if (paneZoom.IsZoomed(screen, layout.ActivePaneId) ||
            !layout.TryResizeToward(layout.ActivePaneId, direction, WorkspaceLayout.ResizeStep, out var resized)) return false;
        ShowPaneLayout(resized);
        return true;
    }
}
