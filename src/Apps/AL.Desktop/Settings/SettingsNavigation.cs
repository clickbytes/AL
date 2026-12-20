namespace AL.Desktop;

internal sealed record SettingsNavigationPage(string Label, string PageId, WorkspaceIcon Icon);

internal static class SettingsNavigation
{
    internal static IReadOnlyList<SettingsNavigationPage> Pages { get; } =
    [
        new("Appearance", "themes", WorkspaceIcon.Theme),
        new("Terminal", "terminal", WorkspaceIcon.Terminal),
        new("Sessions & startup", "sessions", WorkspaceIcon.Sessions),
        new("Keyboard", "keyboard", WorkspaceIcon.Keyboard)
    ];

    internal static bool TryGetTitle(string pageId, out string title)
    {
        title = pageId switch
        {
            "themes" => "Appearance", "typography" => "Typography", "effects" => "Effects",
            "terminal" => "Terminal", "sessions" => "New sessions", "keyboard" => "Keyboard",
            _ => ""
        };
        return title.Length > 0;
    }

    internal static string[] AppearanceTabs => ["themes", "typography", "effects"];
}
