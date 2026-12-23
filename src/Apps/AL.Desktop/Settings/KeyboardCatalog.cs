using Avalonia.Input;

namespace AL.Desktop;

internal static class KeyboardCatalog
{
    internal static string Describe(ShortcutSelection selection)
    {
        var rows = new List<string>();
        var keys = selection.Keys;
        for (var i = 0; i < keys.Length; i++)
        {
            var action = ShortcutSelection.Actions[i];
            var scope = i switch
            {
                0 or 1 => "Application",
                >= 8 and <= 10 => "Terminal",
                _ when action.Id == WorkspaceActionIds.AgentHistory => "Application",
                _ => action.Id == WorkspaceActionIds.AgentNextWaiting ? "Workspace" : action.Id == "session.new" ? "Session" : action.Id?.StartsWith("terminal.", StringComparison.Ordinal) == true
                    ? "Terminal" : "Pane"
            };
            string shortcut = ShortcutSelection.DescribeFor(i, keys[i]);
            if (i == 8 && keys[i] == Key.OemPlus) shortcut += " / Ctrl+= / Ctrl+NumPad+";
            if (i == 9 && keys[i] == Key.OemMinus) shortcut += " / Ctrl+NumPad-";
            if (i == 10 && keys[i] == Key.D0) shortcut += " / Ctrl+NumPad0";
            rows.Add($"{action.Name} ({scope})\t{shortcut}");
        }
        foreach (var action in new[] { ShellAction.NewScreen, ShellAction.Overview, ShellAction.Inspector, ShellAction.FullScreen })
        {
            var binding = ShellBinding.Bind(action, _ => Task.CompletedTask);
            rows.Add($"{binding.Title} (Workspace)\t{binding.Shortcut}");
        }
        rows.AddRange(
        [
            "AL Home (Application)\tCtrl+Shift+H",
            "Switch tabs (Workspace)\tCtrl+Tab / Ctrl+Shift+Tab",
            "Close tool or detach screen (Workspace)\tCtrl+Shift+W",
            "Dismiss active overlay or return from tool (Workspace)\tEsc",
            "Focus adjacent pane (Pane)\tCtrl+Alt+Arrow",
            "Rename selected item (Explorer)\tF2",
            "Find in terminal (Terminal)\tCtrl+Shift+F",
            "Copy selection (Terminal)\tCtrl+Shift+C / Ctrl+C with selection",
            "Paste (Terminal)\tCtrl+Shift+V / Shift+Insert",
            "Scroll history (Terminal)\tShift+PageUp / Shift+PageDown",
            "Select all loaded text (Terminal)\tCommand palette",
            "Previous / next prompt (Terminal)\tCtrl+Shift+Up / Ctrl+Shift+Down"
        ]);
        return string.Join('\n', rows);
    }
}
