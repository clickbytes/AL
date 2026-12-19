using Avalonia.Input;

namespace AL.Desktop;

internal enum ShellAction { NewScreen, Overview, Inspector, FullScreen, NewSession }

// The fixed shortcuts and the palette describe the same actions. User-configurable
// shortcuts and the active tool's close command take precedence in WorkspaceKeyDown.
internal sealed record ShellBinding(ShellAction Action, string Title, Key Shortcut, KeyModifiers Modifiers)
{
    private const KeyModifiers Chord = KeyModifiers.Control | KeyModifiers.Shift;
    private static readonly ShellBinding[] bindings =
    [
        new(ShellAction.NewScreen, "New screen", Key.T, Chord),
        new(ShellAction.Overview, "Toggle session overview", Key.O, Chord),
        new(ShellAction.Inspector, "Toggle session details", Key.I, Chord),
        new(ShellAction.FullScreen, "Toggle full screen", Key.F11, KeyModifiers.None),
        new(ShellAction.NewSession, "New session…", Key.None, KeyModifiers.None)
    ];

    internal static ShellBinding? Resolve(Key key, KeyModifiers modifiers) =>
        key == Key.None ? null : bindings.FirstOrDefault(b => b.Shortcut == key && b.Modifiers == modifiers);

    internal static WorkspaceCommand Bind(ShellAction action, Func<ShellAction, Task> execute, string aliases = "")
    {
        var binding = bindings.Single(b => b.Action == action);
        var shortcut = binding.Shortcut == Key.None ? "" :
            binding.Modifiers == Chord ? $"Ctrl+Shift+{binding.Shortcut}" : binding.Shortcut.ToString();
        return new(binding.Title, shortcut, () => execute(action), aliases);
    }
}
