using Avalonia.Controls;
using Avalonia.Input;

namespace AL.Desktop;

internal sealed class ShortcutBindings(IPanes panes)
{
    internal ShortcutSelection Selection { get; set; } = ShortcutSelection.Default;
    private readonly List<(Control Control, string Label, string Action)> shortcutHints = [];
    internal KeyChord? PaletteShortcut => Selection[WorkspaceActionIds.CommandPalette];

    internal string PaletteShortcutText => Selection.Describe(WorkspaceActionIds.CommandPalette);

    /// <summary>Whether the layout types a character with AltGr and the key. Checks replace it.</summary>
    internal Func<Key, bool, bool> TypesWithAltGr { get; set; } = KeyboardLayout.TypesWithAltGr;

    internal bool IsAlcShortcut(KeyEventArgs e) =>
        Selection.Matches(WorkspaceActionIds.CommandConsole, e.Key, e.KeyModifiers);
    internal bool IsPaletteShortcut(KeyEventArgs e) =>
        Selection.Matches(WorkspaceActionIds.CommandPalette, e.Key, e.KeyModifiers);

    // A tooltip that names a shortcut follows a change of it.
    internal void HintShortcut(Control control, string label, string action)
    {
        shortcutHints.Add((control, label, action));
        ShowHint(control, label, action);
    }

    private void ShowHint(Control control, string label, string action) =>
        ToolTip.SetTip(control, Selection.Text(action) is { Length: > 0 } chord ? $"{label} · {chord}" : label);

    internal void ShowShortcutHints()
    {
        foreach (var (control, label, action) in shortcutHints) ShowHint(control, label, action);
        foreach (var pane in panes.Views.Values) pane.Header.ShowShortcuts(Selection);
    }

    internal WorkspaceCommand WithPaneShortcut(WorkspaceCommand command) =>
        command.Id is { } id && ShortcutCatalog.Find(id, command.Variant) is { } action
            ? command with { Shortcut = Selection.Text(action.Key) } : command;
}
