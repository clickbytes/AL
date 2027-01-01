namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private CommandRegistry? commandRegistry;

    private CommandRegistry Registry => commandRegistry ??= new(CommandSources(),
        new DelegatedCommands("developer", _ => DevCommands()), () => CommandsAvailable, WithPaneShortcut);

    // Every command is listed. One that cannot run says why.
    private IEnumerable<WorkspaceCommand> Commands() => Registry.Commands(CommandContextNow());

    /// <summary>What a shortcut or a button runs: the command of the palette, with the palette's refusal.</summary>
    internal async Task RunCommandAsync(string id, string? variant = null)
    {
        if (CommandsAvailable && Registry.Find(CommandContextNow(), id, variant) is { } command)
            await RunAsync(command);
    }

    private async Task RunAsync(WorkspaceCommand command)
    {
        if (command.UnavailableReason is { } reason) Notify(reason, NoticeSeverity.Warning);
        else await command.Execute();
    }

    // The AL console refuses an action that the palette has too in the palette's words.
    private string? ListedRefusal(string capability) => WorkspaceActionIds.CommandOf(capability) is { } id
        ? Registry.Find(CommandContextNow(), id)?.UnavailableReason : null;

    private CommandContext CommandContextNow()
    {
        var view = ActiveViewId;
        var target = CaptureCommandTarget(view);
        bool Current() => CommandsAvailable && CommandBlocker(target) is null;
        var screen = displayedTab;
        var layout = ActiveLayout;
        var screenLabel = screen is Guid shown ? PaletteScreenLabel(shown) : "";
        var terminal = ActiveController.Current;
        var generation = controller.Generation;
        return new()
        {
            State = new(screen is not null && layout is not null, tools.IsVisible, !controller.Connected,
                controller.Busy),
            View = view, Screen = screen, Layout = layout, Terminal = terminal, Writer = target.Writer,
            SessionId = Workspace.Id,
            SessionLabel = PaletteSessionLabel(),
            ScreenLabel = screenLabel,
            PaneLabel = screen is Guid of && layout is not null
                ? $"{screenLabel} / {PalettePaneLabel(of, layout.ActivePaneId)}" : "",
            TerminalLabel = terminal is null ? "" : $"{ShellName(terminal.Shell)} · PID {terminal.ProcessId}",
            PreferredShell = defaultShell ?? WorkspaceTabs.Preferred(controller.Shells),
            Host = new(controller),
            Selection = new(view, Current, RunWorkspaceActionAsync),
            Current = Current,
            TargetBlocker = () => CommandBlocker(target),
            // What is shown when the palette opens is what a command of the screen acts on.
            SameScreen = () => !tools.IsVisible && ActiveLayout == layout && Current(),
            SameHost = () => controller.Connected && controller.Generation == generation
        };
    }
}
