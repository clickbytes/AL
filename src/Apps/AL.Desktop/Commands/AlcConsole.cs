using AL.Commands;
using Avalonia.Input;

namespace AL.Desktop;

internal sealed class AlcConsole(
    CommandScope scope, CommandsPanel panel, CommandPalette palette, TerminalSearchPanel search,
    IDialogs dialogs, INavigator navigator, IActivePane active, WindowTheme theme,
    WorkspaceActions actions, AlcEffects effects)
{
    internal static readonly CapabilityRegistry Capabilities =
        CapabilityRegistry.ForDesktop(TerminalTheme.All.Select(t => t.Name).ToArray());
    private readonly CommandCatalog commandCatalog = new(Capabilities);
    private readonly AlcHistory history = new(Capabilities);
    private ContributedCommands? contributedCommands;
    private AlcTarget? currentTarget;
    private bool invalidationShown;
    private IInputElement? returnFocus;

    internal ContributedCommands Contributed
    {
        get
        {
            if (contributedCommands is not null) return contributedCommands;
            commandCatalog.Changed += panel.RefreshCommands;
            return contributedCommands = new(commandCatalog, command => dialogs.ConfirmAsync($"{command.Title}?",
                "Run this command now?", "Run", ConfirmationKind.Neutral));
        }
    }

    internal void RefreshScope()
    {
        if (panel.IsVisible && !invalidationShown && currentTarget?.TargetBlocker is { } blocker)
        {
            invalidationShown = true;
            panel.RefreshScope(blocker);
        }
    }

    internal void Open(Func<IInputElement?> focus, Func<string?> title)
    {
        if (scope.Closing || !panel.CanOpen) return;
        search.Dismiss(false);
        if (palette.IsVisible) palette.Dismiss();
        returnFocus = focus();
        var capturedView = scope.View;
        var target = new AlcTarget(scope, scope.Capture(capturedView), active, theme, actions, effects);
        currentTarget = target;
        invalidationShown = false;
        var label = capturedView is null ? "Window" : $"Window and active pane · {title()}";
        var prompt = new AlcPrompt(commandCatalog, history,
            new ContributedAlcTarget(target, Contributed, capturedView, () => target.TargetBlocker,
                id => actions.RunAsync(id, capturedView)),
            capturedView, () => target.TargetBlocker is null);
        panel.Open(label, prompt.Suggest, prompt.History, () => history.Entries.Count > 0, history.Clear,
            prompt.Preview, prompt.ExecuteAsync);
    }

    internal void RestoreFocus()
    {
        var previous = returnFocus;
        returnFocus = null;
        if (invalidationShown || previous is TerminalView || previous?.Focus() != true)
            navigator.RestoreFocus();
        currentTarget = null;
    }
}
