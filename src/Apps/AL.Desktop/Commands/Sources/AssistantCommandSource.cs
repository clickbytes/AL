namespace AL.Desktop;

/// <summary>What the commands of Ask AL run.</summary>
internal sealed record AssistantActions
{
    internal required Func<Task> Ask { get; init; }
    internal required Func<Task> AskInDock { get; init; }
    internal required Func<Task> Configure { get; init; }
    internal required Func<Task> ConfigureSpeech { get; init; }
}

/// <summary>Ask AL and its settings.</summary>
internal sealed class AssistantCommandSource(AssistantActions actions) : ICommandSource
{
    public IEnumerable<WorkspaceCommand> Commands(CommandContext context)
    {
        yield return new("Ask AL", "", actions.Ask, "memory activity timeline right dock AI", PaletteCategory.Window,
            Id: WorkspaceActionIds.AskAssistant);
        yield return new("Open Ask AL in right dock", "", actions.AskInDock, "memory panel AI",
            PaletteCategory.Window, Id: "assistant.dock");
        yield return new("AL Assistant settings…", "", actions.Configure, "memory models account projects privacy",
            PaletteCategory.Window, Id: "assistant.settings");
        yield return new("STT settings…", "", actions.ConfigureSpeech,
            "speech microphone device CUDA GPU CPU benchmark", PaletteCategory.Window, Id: "voice.settings");
    }
}
