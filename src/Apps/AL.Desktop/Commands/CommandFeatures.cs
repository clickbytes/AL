namespace AL.Desktop;

/// <summary>Shared by shortcut selection, the command catalog and dispatch of a previously listed action.</summary>
internal static class CommandFeatures
{
    internal static bool IsEnabled(string? id, DesktopFeatures features, string? variant = null) =>
        Required(id, variant) is not { } feature || features.IsEnabled(feature);

    internal static DesktopFeature? Required(string? id, string? variant) => id switch
    {
        WorkspaceActionIds.AskAssistant or "assistant.dock" or "assistant.settings" =>
            DesktopFeature.AskAl,
        WorkspaceActionIds.SpeechToText or "voice.settings" => DesktopFeature.Stt,
        WorkspaceActionIds.Files or "tools.recent" or "tools.basket" => DesktopFeature.Files,
        "tools.ports" or "tools.listener" => DesktopFeature.Ports,
        "tools.review" or "tools.review.add" => DesktopFeature.TaskReview,
        "tools.diff" => DesktopFeature.OutputComparison,
        "tools.recipes.save" or "tools.recipes.start" => DesktopFeature.Recipes,
        "dock.show" when variant == "Files" => DesktopFeature.Files,
        "dock.show" when variant == "Assistant" => DesktopFeature.AskAl,
        _ => null
    };
}
