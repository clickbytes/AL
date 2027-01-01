using AL.Workspaces;

namespace AL.Desktop;

/// <summary>Ask only for a pane still owned by the writer that was present at launch.</summary>
internal sealed class RecipeCommandOffer(IPanes panes, IWindowLife life, ICommandRunner commands,
    IActivePane active, IDialogs dialogs, INotices notices, INavigator navigator, InputScopes input,
    Func<Guid, bool> select, Action focus, Func<string, string> shellName)
{
    internal async Task OfferAsync(WorkspacePaneSnapshot pane, Pane view, string folder,
        string command, Func<bool> sameWriter)
    {
        if (life.Ending || !commands.Available || !sameWriter() || panes.Views.GetValueOrDefault(pane.Id) != view) return;
        var tab = panes.Layouts.FirstOrDefault(pair => pair.Value.Panes.Any(leaf => leaf.PaneId == pane.Id)).Key;
        if (!select(tab)) return;
        navigator.ActivatePane(pane.Id);
        focus();
        if (active.Terminal != view.Terminal || view.Controller.ActiveWriter is not { } writer ||
            view.Controller.Current is not { Exited: false } terminal) return;
        var current = active.Capture();
        bool Valid() => current() && sameWriter() && input.TerminalHasKeys &&
            active.Terminal == view.Terminal && active.Controller == view.Controller;
        if (!await dialogs.ConfirmAsync($"Insert into {shellName(pane.ProfileId)} · PID {terminal.ProcessId}?",
            $"Started in {folder}\n\n{command}\n\nCheck the prompt before inserting. AL will not press Enter.",
            "Insert", ConfirmationKind.Destructive) || !Valid()) return;
        await TerminalPaste.RunAsync(view.Terminal, view.Controller, writer, Valid,
            () => Task.FromResult<string?>(command), message => notices.Refuse(message));
    }
}
