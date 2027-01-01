namespace AL.Desktop;

/// <summary>Shared by shortcut selection, the command catalog and dispatch of a previously listed action.</summary>
internal static class CommandFeatures
{
    internal static bool IsEnabled(string? id, DesktopFeatures features, string? variant = null) => id switch
    {
        WorkspaceActionIds.AskAssistant or "assistant.dock" or "assistant.settings" =>
            features.IsEnabled(DesktopFeature.AskAl),
        WorkspaceActionIds.SpeechToText or "voice.settings" => features.IsEnabled(DesktopFeature.Stt),
        WorkspaceActionIds.Files or "tools.recent" or "tools.basket" => features.IsEnabled(DesktopFeature.Files),
        "tools.ports" or "tools.listener" => features.IsEnabled(DesktopFeature.Ports),
        "tools.review" or "tools.review.add" => features.IsEnabled(DesktopFeature.TaskReview),
        "tools.diff" => features.IsEnabled(DesktopFeature.OutputComparison),
        "tools.recipes.save" or "tools.recipes.start" => features.IsEnabled(DesktopFeature.Recipes),
        "dock.show" when variant == "Files" => features.IsEnabled(DesktopFeature.Files),
        "dock.show" when variant == "Assistant" => features.IsEnabled(DesktopFeature.AskAl),
        _ => true
    };
}
