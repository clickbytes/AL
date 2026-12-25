using Avalonia.Input;

namespace AL.Desktop;

internal enum ShellAction { NewScreen, Overview, Inspector, FullScreen, NewSession, Settings }

// The shortcuts that also work from a tool page. The palette describes the same actions.
internal sealed record ShellBinding(ShellAction Action, string Title, string Id, PaletteCategory Category,
    string Aliases = "")
{
    private static readonly ShellBinding[] bindings =
    [
        new(ShellAction.NewScreen, "New screen", WorkspaceActionIds.NewScreen, PaletteCategory.Screen, "new tab"),
        new(ShellAction.Overview, "Show or hide Explorer", WorkspaceActionIds.Explorer, PaletteCategory.App,
            "sidebar toggle session overview"),
        new(ShellAction.Inspector, "Show or hide Details", WorkspaceActionIds.Details, PaletteCategory.App,
            "inspector toggle session details"),
        new(ShellAction.FullScreen, "Toggle full screen", WorkspaceActionIds.FullScreen, PaletteCategory.Window),
        new(ShellAction.NewSession, "New session…", WorkspaceActionIds.NewSession, PaletteCategory.Session),
        new(ShellAction.Settings, "Settings", WorkspaceActionIds.Settings, PaletteCategory.App, "preferences")
    ];

    internal static bool Handles(string id) => bindings.Any(binding => binding.Id == id);

    internal static ShellAction? Resolve(ShortcutSelection shortcuts, Key key, KeyModifiers modifiers) =>
        shortcuts.Match(key, modifiers) is { } pressed
            ? bindings.FirstOrDefault(binding => binding.Id == pressed.Id)?.Action : null;

    internal static WorkspaceCommand Bind(ShellAction action, Func<ShellAction, Task> execute, string aliases = "")
    {
        var binding = bindings.Single(b => b.Action == action);
        return new(binding.Title, "", () => execute(action), $"{binding.Aliases} {aliases}".Trim(), binding.Category,
            Id: binding.Id);
    }
}
