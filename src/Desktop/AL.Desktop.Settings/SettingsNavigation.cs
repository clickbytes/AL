namespace AL.Desktop;

internal sealed record SettingsNavigationPage(string Label, string PageId, WorkspaceIcon Icon);

internal static class SettingsNavigation
{
    internal static IReadOnlyList<SettingsNavigationPage> Pages { get; } =
    [
        new("Appearance", "appearance", WorkspaceIcon.Theme),
        new("Terminal", "terminal", WorkspaceIcon.Terminal),
        new("Sessions & startup", "sessions", WorkspaceIcon.Sessions),
        new("Keyboard", "keyboard", WorkspaceIcon.Keyboard),
        new("Agent accounts", "agents", WorkspaceIcon.Plug),
        new("Features", "features", WorkspaceIcon.Extensions)
    ];

    /// <summary>The position of a page, or -1.</summary>
    internal static int IndexOf(string pageId)
    {
        for (var i = 0; i < Pages.Count; i++)
            if (Pages[i].PageId == pageId) return i;
        return -1;
    }
}
