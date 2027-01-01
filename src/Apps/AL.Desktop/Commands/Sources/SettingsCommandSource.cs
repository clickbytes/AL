namespace AL.Desktop;

/// <summary>What the commands of the settings run.</summary>
internal sealed record SettingsActions
{
    internal required Func<bool> HasThemes { get; init; }
    internal required Func<SettingsTarget, Task> Open { get; init; }
    internal required Func<Task> OpenSettings { get; init; }
    internal required Func<SettingsTarget, bool> CanNavigate { get; init; }
    internal required Func<Task> ChooseWindowTheme { get; init; }
    internal required Func<Task> DiscoverTools { get; init; }
    internal required Func<Task> ReviewSavedTool { get; init; }
}

/// <summary>Settings, their fields, and the choices for new terminals.</summary>
internal sealed class SettingsCommandSource(SettingsActions actions)
{
    internal IEnumerable<WorkspaceCommand> Theme(CommandContext context)
    {
        if (!actions.HasThemes()) yield break;
        var theme = Field("appearance.theme");
        yield return new("Change theme…", "", () => actions.Open(theme), "appearance color palette",
            PaletteCategory.App, Id: "settings.theme");
        yield return new("Theme for this window…", "", actions.ChooseWindowTheme, "appearance color palette own",
            PaletteCategory.Window, Id: "theme.window");
    }

    internal IEnumerable<WorkspaceCommand> Fields(CommandContext context)
    {
        yield return new("Settings", "", actions.OpenSettings, "preferences", PaletteCategory.App,
            Id: WorkspaceActionIds.Settings);
        foreach (var action in WorkspacePalette.Settings(SettingsFieldCatalog.PaletteCatalog, actions.Open,
            actions.CanNavigate))
            yield return action;
    }

    internal IEnumerable<WorkspaceCommand> Shortcuts(CommandContext context)
    {
        var target = Field("keyboard.shortcuts");
        yield return new("Change keyboard shortcuts…", "", () => actions.Open(target),
            "configure commands palette key bindings");
    }

    internal IEnumerable<WorkspaceCommand> Launch(CommandContext context)
    {
        var options = SessionPalette.LaunchOptions(() => actions.Open(new("sessions", "sessions.shell")),
            actions.DiscoverTools, actions.ReviewSavedTool, () => actions.Open(new("sessions", "sessions.domain")));
        foreach (var action in context.Host.LaunchOptions(options))
            yield return action.Blocked(context.State.Host);
    }

    private static SettingsTarget Field(string id) =>
        SettingsFieldCatalog.Catalog.Single(entry => entry.Target.FieldId == id).Target;
}
