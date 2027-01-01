using AL.Extensions;
using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>What the commands of the application run.</summary>
internal sealed record AppActions
{
    internal required Func<Task> Home { get; init; }
    internal required Func<Task> AgentHistory { get; init; }
    internal required Func<Task> Files { get; init; }
    internal required Func<Task> Resources { get; init; }
    internal required Func<Task> Budgets { get; init; }

    /// <summary>Shows or hides Details; does nothing while a page covers the terminal.</summary>
    internal required Action ToggleDetails { get; init; }

    internal required Action OpenConsole { get; init; }
    internal required Func<Task> OpenLogs { get; init; }
    internal required Func<bool> HasNotice { get; init; }
    internal required Action ShowNotices { get; init; }
    internal required Action DismissNotice { get; init; }
    internal required Func<IReadOnlyList<ExtensionPackage>> Extensions { get; init; }
    internal required Func<Task> ChooseExtensions { get; init; }
    internal required Func<Task> Reconnect { get; init; }
}

/// <summary>Pages, panels, notices and the host connection: what belongs to no screen or terminal.</summary>
internal sealed class AppCommandSource(AppActions actions)
{
    internal IEnumerable<WorkspaceCommand> Pages(CommandContext context)
    {
        yield return new("Home", "", actions.Home, "dashboard overview", Id: WorkspaceActionIds.Home);
        yield return new("Agent history", "", actions.AgentHistory, "runs resume conversation",
            PaletteCategory.Session, Id: WorkspaceActionIds.AgentHistory);
        yield return new("Open Files", "", actions.Files, "file manager folders copy move commander",
            PaletteCategory.App, Id: WorkspaceActionIds.Files);
    }

    internal IEnumerable<WorkspaceCommand> Resources(CommandContext context) =>
        WorkspacePalette.Resources(actions.Resources, actions.Budgets);

    internal IEnumerable<WorkspaceCommand> Details(CommandContext context)
    {
        yield return new WorkspaceCommand("Show or hide Details", "", CommandSteps.Immediate(actions.ToggleDetails),
                "inspector toggle session details", PaletteCategory.App, Id: WorkspaceActionIds.Details)
            .Blocked(context.State.ToolPage ? CommandAvailability.ReturnToTerminal : null);
    }

    internal IEnumerable<WorkspaceCommand> Console(CommandContext context)
    {
        yield return new(CommandsPanel.ConsoleName, "", CommandSteps.Immediate(actions.OpenConsole), "commands",
            Id: WorkspaceActionIds.CommandConsole);
    }

    internal IEnumerable<WorkspaceCommand> Logs(CommandContext context)
    {
        yield return new("Open log folder", "", actions.OpenLogs, "logs failure error diagnostics",
            PaletteCategory.App, Id: "logs.open");
    }

    // Tab in a terminal goes to the program, so the controls of the bar need commands.
    internal IEnumerable<WorkspaceCommand> Notices(CommandContext context)
    {
        yield return new("Show notices", "", CommandSteps.Immediate(actions.ShowNotices), "history messages errors",
            PaletteCategory.App, Id: "notices.show");
        yield return new("Dismiss notice", "", CommandSteps.Immediate(actions.DismissNotice), "close message",
            PaletteCategory.App, UnavailableReason: actions.HasNotice() ? null : "No notice is shown.",
            Id: "notices.dismiss");
    }

    internal IEnumerable<WorkspaceCommand> Extensions(CommandContext context)
    {
        if (!PreviewFeatures.ExtensionsEnabled) yield break;
        yield return new("Manage external extensions", "", actions.ChooseExtensions);
        foreach (var operation in ExtensionPalette.Operations(actions.Extensions(), actions.ChooseExtensions))
            yield return operation;
    }

    internal IEnumerable<WorkspaceCommand> Reconnect(CommandContext context)
    {
        yield return new("Reconnect to the session host", "", actions.Reconnect, "connect reconnect",
            PaletteCategory.App, Id: "host.reconnect",
            UnavailableReason: context.State.Offline ? null : "Already connected to the session host");
    }
}
