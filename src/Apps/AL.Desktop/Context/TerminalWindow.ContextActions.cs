namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private IEnumerable<WorkspaceCommand> ProductivityActions()
    {
        var current = CaptureLocationTarget();
        var view = ActiveTerminal;
        var blocked = tools.IsVisible ? CommandAvailability.ReturnToTerminal :
            view.SearchFrame is null ? CommandAvailability.NoTerminal : null;
        yield return Item("context", "Context actions…", "selection inspect lens JSON HTTP timestamp color path Git",
            () => ShowContextAsync(view), blocked, "Ctrl+.");
        yield return Item("ports", "Port Explorer", "TCP localhost server listener process", () => ShowPortsAsync());
        yield return Item("review", "Task review", "tasks changes git diff problems context basket",
            () => ReviewTaskAsync(), blocked);
        yield return Item("scratch", "Scratchpad", "session notes clipboard", () => ShowScratchpadAsync());
        if (VoiceProcess.Installed)
            yield return Item(WorkspaceActionIds.SpeechToTextTool, "STT…",
                "speech to text speech-to-text voice microphone offline transcription prompt",
                OpenVoiceAsync, blocked ?? (ActiveController.CanWrite ? null : "Select a writable terminal."));
        if (!ShowingFiles)
        {
            yield return Item("basket", "File basket", "collect paths copy files", ShowBasketAsync);
            yield return Item("recent", "Recent folders", "browse Files directories history", RecentFoldersAsync);
        }
        yield return Item("watch", "Watch this terminal…", "notify finished output silence failure input", WatchTerminalAsync, blocked);
        yield return Item("diff", "Compare output…", "output diff changes", CompareOutputAsync, blocked);
        yield return Item("diagnostics", "Compiler diagnostics", "errors warnings files lines", ShowDiagnosticsAsync, blocked);
        yield return Item("recipes.save", "Save session recipe…", "template layout", SaveRecipeAsync, blocked);
        yield return Item("recipes.start", "Start session recipe…", "template launch", StartRecipeAsync);
        if (blocked is null && view.SelectedContext() is { Length: > 0 } selected)
        {
            foreach (var action in TextActions(selected))
                yield return Item(action.Id, action.Title, action.Aliases, action.Run);
        }
        else yield return Item("send", "Send selection to…", "send to terminal agent scratchpad",
            () => Task.CompletedTask, blocked ?? (view.HasSelection ? "Select a smaller range." : CommandAvailability.NoSelection));

        WorkspaceCommand Item(string id, string title, string aliases, Func<Task> run,
            string? reason = null, string key = "") =>
            new WorkspaceCommand(title, key, run, aliases, PaletteCategory.Terminal,
                UnavailableReason: reason, Id: "tools." + id).When(current);
    }

    private ContextActionRegistry? contextRegistry;

    private ContextActionRegistry CreateContextRegistry()
    {
        var registry = new ContextActionRegistry();
        registry.Register(InspectActions);
        registry.Register(TransferActions);
        return registry;
    }

    private IEnumerable<ContextAction> TextActions(string source) =>
        (contextRegistry ??= CreateContextRegistry()).For(source, RemoteLocationBlocker(ActiveController) is null);

    private IEnumerable<ContextAction> InspectActions(ContextText source)
    {
        var text = source.Value;
        if (PortHint.Find(text) is { } port)
            yield return new("listener", $"Inspect local port {port}", "localhost TCP process", () => ShowPortsAsync(port));
        if (text.Length is > 1 and <= 131072 && text[0] is '{' or '[')
            yield return new("json", "Inspect JSON", "format tree", () => QuickLook.ShowJsonAsync(Dialogs, text, CaptureLocationTarget()));
        foreach (var lens in TextLenses.Detect(text))
            yield return new(lens.Title, lens.Title, "lens convert", () =>
                ToolPicker.InspectAsync(Dialogs, lens.Title, lens.Body, lens.Color));
        if (TextLenses.IsCommit(text) && source.Local)
            yield return new("commit", "Inspect Git commit", "hash diff author", () => ReviewGitAsync(text));
    }

    private IEnumerable<ContextAction> TransferActions(ContextText source)
    {
        yield return new("send", "Send to…", "send selection to terminal agent scratchpad", () => SendToAsync(new(source.Original)));
        yield return new("append", "Add to scratchpad", "save note", () => ShowScratchpadAsync(source.Original));
        yield return new("review.add", "Add to task context", "review selection basket",
            () => ReviewTaskAsync(new("Terminal text", source.Original)));
    }

    private IEnumerable<WorkspaceCommand> MenuContext(IPaneHandle pane, LocationHit? hit)
    {
        var captured = new CommandTarget(pane.Controller, pane.PaneId, navigation.Revision);
        var source = pane.Terminal.ContextText(hit, true);
        var local = RemoteLocationBlocker(pane.Controller) is null;
        foreach (var action in (contextRegistry ??= CreateContextRegistry()).For(source, local))
            yield return new WorkspaceCommand(action.Title, "", () =>
            {
                if (!CommandsAvailable || tools.IsVisible ||
                    captured.Blocker(pane.Controller, pane.PaneId, navigation.Revision, closing) is not null ||
                    (ActiveTerminal != pane.Terminal && !pane.Activate()) || ActiveTerminal != pane.Terminal)
                {
                    Refuse(CommandAvailability.Outdated);
                    return Task.CompletedTask;
                }
                return action.Run();
            });
    }

    private Task ShowContextAsync(TerminalView view)
    {
        var hit = view.HasSelection ? null : view.HoveredLocation();
        var value = view.ContextText(hit, false);
        var choices = new List<ToolChoice>();
        if (hit?.Link is { } link && TerminalView.Decide(link) is { } decision)
        {
            choices.Add(new("Open link", decision.Target, () => view.OpenLinkAsync(link)));
            choices.Add(new("Copy link", decision.Target, () => view.CopyLinkAsync(link)));
        }
        if (hit?.Location is { } path && ActivePaneHandle() is { } pane)
        {
            var actions = CommandsForLocation(pane, path);
            foreach (var cmd in new[] { actions.Open }.Concat(actions.Common).Concat(actions.More))
                if (cmd.UnavailableReason is null) choices.Add(new(cmd.Title, cmd.Target, cmd.Execute));
        }
        foreach (var action in TextActions(value))
            choices.Add(new(action.Title, value[..Math.Min(value.Length, 200)], action.Run));
        choices.Add(new("Find locations on screen", "Links, files and folders", () => FindLocationsAsync(view)));
        choices.Add(new("Compiler diagnostics", "Errors and warnings", ShowDiagnosticsAsync));
        choices.Add(new("Task review", "Review changes, problems and selected context", () => ReviewTaskAsync()));
        choices.Add(new("Port Explorer", "Inspect local TCP listeners", () => ShowPortsAsync()));
        choices.Add(new("Watch this terminal…", "Notify when a condition is met", WatchTerminalAsync));
        choices.Add(new("Compare output…", "Compare commands or panes", CompareOutputAsync));
        choices.Add(new("Scratchpad", "Session notes", () => ShowScratchpadAsync()));
        return ToolPicker.ShowAsync(Dialogs, Notices, "Context actions", choices, CaptureLocationTarget());
    }

    private async Task ReviewGitAsync(string? commit, TerminalLocation? source = null)
    {
        var current = CaptureLocationTarget();
        var folder = source is null ? (ActivePane?.Footer ?? primaryFooter).LastFolder : Path.GetDirectoryName(source.Path);
        if (string.IsNullOrEmpty(folder)) folder = await Dialogs.PickFolderAsync("Choose a Git repository");
        if (folder is null || !current() || !await Dialogs.ConfirmAsync("Git Lens",
            $"Run Git in this trusted folder?\n\n{folder}\n\n{commit ?? source?.Display}", "Inspect", ConfirmationKind.Neutral)
            || !current()) return;
        try
        {
            var title = commit is null ? "Git blame · HEAD" : $"Git · {commit}";
            var result = await PreviewRead.RunAsync(Dialogs, title, $"Reading Git history · {Path.GetFileName(folder)}…",
                Task.Run(() => GitLens.ReadAsync(folder, commit, source?.Path, source?.Line)), current);
            if (result is not null && current()) await ToolPicker.InspectAsync(Dialogs, title, result);
        }
        catch (Exception ex) when (LocationFailure(ex)) { Refuse(ex.Message); }
    }
}
