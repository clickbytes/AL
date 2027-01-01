namespace AL.Desktop;

/// <summary>One name and target for a feature in the page, search results and saved edits.</summary>
internal sealed record FeatureOption(DesktopFeature Feature, string FieldId, string Label, string Hint, string Aliases)
{
    internal static IReadOnlyList<FeatureOption> All { get; } = Array.AsReadOnly<FeatureOption>(
    [
        new(DesktopFeature.AskAl, "features.ask-al", "Ask AL",
            "Ask questions about your projects. You can type with STT turned off.",
            "assistant AI memory questions chat"),
        new(DesktopFeature.Stt, "features.stt", "STT",
            "Turn speech into text locally. Opening AL never starts recording.",
            "speech to text speech-to-text voice microphone audio transcription recording"),
        new(DesktopFeature.Files, "features.files", "Files and Quick Look",
            "Browse folders, copy files and preview their contents.",
            "file manager preview browser folders basket"),
        new(DesktopFeature.Ports, "features.ports", "Port Explorer",
            "See which processes are listening on local ports.",
            "ports TCP localhost server network"),
        new(DesktopFeature.TaskReview, "features.task-review", "Task review",
            "Review changes and problems from a task.",
            "git changes problems results"),
        new(DesktopFeature.Recipes, "features.recipes", "Session recipes",
            "Save a terminal layout as a recipe and start it again.",
            "template layout start launch"),
        new(DesktopFeature.OutputComparison, "features.output-comparison", "Compare output",
            "See the differences between two sets of terminal output.",
            "comparison diff text")
    ]);

    internal SettingsFieldCatalog.Entry SearchEntry => new(Label, "Features",
        $"enable disable show hide optional {Aliases}", new("features", FieldId), "settings." + FieldId);
}
