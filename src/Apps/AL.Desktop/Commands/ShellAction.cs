using Avalonia.Input;

namespace AL.Desktop;

internal enum ShellAction { NewScreen, Overview, Inspector, FullScreen, NewSession, Settings }

// The shortcuts that also work from a tool page. The palette describes the same actions.
internal sealed record ShellBinding(ShellAction Action, string Title, string Id)
{
    private static readonly ShellBinding[] bindings =
    [
        new(ShellAction.NewScreen, "New screen", WorkspaceActionIds.NewScreen),
        new(ShellAction.Overview, "Toggle session overview", WorkspaceActionIds.Explorer),
        new(ShellAction.Inspector, "Toggle session details", WorkspaceActionIds.Details),
        new(ShellAction.FullScreen, "Toggle full screen", WorkspaceActionIds.FullScreen),
        new(ShellAction.NewSession, "New session…", WorkspaceActionIds.NewSession),
        new(ShellAction.Settings, "Settings", WorkspaceActionIds.Settings)
    ];

    internal static bool Handles(string id) => bindings.Any(binding => binding.Id == id);

    internal static ShellAction? Resolve(ShortcutSelection shortcuts, Key key, KeyModifiers modifiers) =>
        shortcuts.Match(key, modifiers) is { } pressed
            ? bindings.FirstOrDefault(binding => binding.Id == pressed.Id)?.Action : null;

    internal static WorkspaceCommand Bind(ShellAction action, Func<ShellAction, Task> execute, string aliases = "")
    {
        var binding = bindings.Single(b => b.Action == action);
        return new(binding.Title, "", () => execute(action), aliases, Id: binding.Id);
    }
}
