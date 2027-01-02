namespace AL.Desktop;

/// <summary>Build both menus from the same selection and revalidate their original pane before invoking an action.</summary>
internal sealed class ContextActions(IActivePane active, IPanes panes, IToolPicker picker, IDialogs dialogs,
    INotices notices, WorkspaceToolHost pages, PortExplorer ports, WindowNavigationState navigation,
    ICommandRunner commands, IWindowLife life, SessionNotes notes, HandoffPicker handoffs, TaskReview review,
    LocationCommands locations, ToolCommands tools, Func<DesktopFeature, bool>? enabled = null,
    Func<DesktopFeature, Func<bool>>? captureFeature = null)
{
    private bool Enabled(DesktopFeature feature) => enabled?.Invoke(feature) ?? true;

    // Context pickers and right-click menus can outlive a change in another window.
    private Func<Task> WhileEnabled(DesktopFeature feature, Func<Task> run)
    {
        var current = captureFeature?.Invoke(feature) ?? (() => Enabled(feature));
        return () =>
        {
            if (current()) return run();
            notices.Refuse(CommandAvailability.Outdated);
            return Task.CompletedTask;
        };
    }

    internal IEnumerable<WorkspaceCommand> ProductivityActions()
    {
        var current = active.Capture();
        var view = active.Terminal;
        var blocked = pages.IsVisible ? CommandAvailability.ReturnToTerminal :
            view.SearchFrame is null ? CommandAvailability.NoTerminal : null;
        yield return Item("context", "Context actions…", "selection inspect lens JSON HTTP timestamp color path Git",
            () => ShowContextAsync(view), blocked, "Ctrl+.");
        yield return Item("ports", "Port Explorer", "TCP localhost server listener process", () => ports.ShowAsync());
        yield return Item("review", "Task review", "tasks changes git diff problems context basket",
            () => review.ShowAsync(), blocked);
        yield return Item("scratch", "Scratchpad", "session notes clipboard", () => notes.ShowAsync());
        if (VoiceProcess.Installed)
            yield return Item(WorkspaceActionIds.SpeechToTextTool, "STT…",
                "speech to text speech-to-text voice microphone offline transcription prompt",
                tools.Speech, blocked ?? (active.Controller.CanWrite ? null : "Select a writable terminal."));
        if (pages.Current != FileBrowser.Name)
        {
            yield return Item("basket", "File basket", "collect paths copy files", tools.Basket);
            yield return Item("recent", "Recent folders", "browse Files directories history", tools.Recent);
        }
        yield return Item("watch", "Watch this terminal…", "notify finished output silence failure input", tools.Watch, blocked);
        yield return Item("diff", "Compare output…", "output diff changes", tools.Compare, blocked);
        yield return Item("diagnostics", "Compiler diagnostics", "errors warnings files lines", tools.Diagnostics, blocked);
        yield return Item("recipes.save", "Save session recipe…", "template layout", tools.SaveRecipe, blocked);
        yield return Item("recipes.start", "Start session recipe…", "template launch", tools.StartRecipe);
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
        (contextRegistry ??= CreateContextRegistry()).For(source, locations.Blocker(active.Controller) is null);

    private IEnumerable<ContextAction> InspectActions(ContextText source)
    {
        var text = source.Value;
        if (Enabled(DesktopFeature.Ports) && PortHint.Find(text) is { } port)
            yield return new("listener", $"Inspect local port {port}", "localhost TCP process",
                WhileEnabled(DesktopFeature.Ports, () => ports.ShowAsync(port)));
        if (text.Length is > 1 and <= 131072 && text[0] is '{' or '[')
            yield return new("json", "Inspect JSON", "format tree", () => QuickLook.ShowJsonAsync(dialogs, text, active.Capture()));
        foreach (var lens in TextLenses.Detect(text))
            yield return new(lens.Title, lens.Title, "lens convert", () =>
                picker.InspectAsync(lens.Title, lens.Body, lens.Color));
        if (TextLenses.IsCommit(text) && source.Local)
            yield return new("commit", "Inspect Git commit", "hash diff author", () => ReviewGitAsync(text));
    }

    private IEnumerable<ContextAction> TransferActions(ContextText source)
    {
        yield return new("send", "Send to…", "send selection to terminal agent scratchpad", () => handoffs.SendToAsync(new(source.Original)));
        yield return new("append", "Add to scratchpad", "save note", () => notes.ShowAsync(source.Original));
        if (!Enabled(DesktopFeature.TaskReview)) yield break;
        yield return new("review.add", "Add to task context", "review selection basket",
            WhileEnabled(DesktopFeature.TaskReview, () => review.ShowAsync(new("Terminal text", source.Original))));
    }

    internal IEnumerable<WorkspaceCommand> MenuContext(IPaneHandle pane, LocationHit? hit)
    {
        var captured = new CommandTarget(pane.Controller, pane.PaneId, navigation.Revision);
        var source = pane.Terminal.ContextText(hit, true);
        var local = locations.Blocker(pane.Controller) is null;
        foreach (var action in (contextRegistry ??= CreateContextRegistry()).For(source, local))
            yield return new WorkspaceCommand(action.Title, "", () =>
            {
                if (!commands.Available || pages.IsVisible ||
                    captured.Blocker(pane.Controller, pane.PaneId, navigation.Revision, life.Ending) is not null ||
                    (active.Terminal != pane.Terminal && !pane.Activate()) || active.Terminal != pane.Terminal)
                {
                    notices.Refuse(CommandAvailability.Outdated);
                    return Task.CompletedTask;
                }
                return action.Run();
            });
    }

    internal Task ShowContextAsync(TerminalView view)
    {
        var hit = view.HasSelection ? null : view.HoveredLocation();
        var value = view.ContextText(hit, false);
        var choices = new List<ToolChoice>();
        if (hit?.Link is { } link && TerminalView.Decide(link) is { } decision)
        {
            choices.Add(new("Open link", decision.Target, () => view.OpenLinkAsync(link)));
            choices.Add(new("Copy link", decision.Target, () => view.CopyLinkAsync(link)));
        }
        if (hit?.Location is { } path && locations.Pane() is { } pane)
        {
            var actions = locations.Commands(pane, path);
            foreach (var cmd in new[] { actions.Open }.OfType<WorkspaceCommand>().Concat(actions.Common).Concat(actions.More))
                if (cmd.UnavailableReason is null) choices.Add(new(cmd.Title, cmd.Target, cmd.Execute));
        }
        foreach (var action in TextActions(value))
            choices.Add(new(action.Title, value[..Math.Min(value.Length, 200)], action.Run));
        choices.Add(new("Find locations on screen", "Links, files and folders", () => locations.Find(view)));
        choices.Add(new("Compiler diagnostics", "Errors and warnings", tools.Diagnostics));
        if (Enabled(DesktopFeature.TaskReview))
            choices.Add(new("Task review", "Review changes, problems and selected context",
                WhileEnabled(DesktopFeature.TaskReview, () => review.ShowAsync())));
        if (Enabled(DesktopFeature.Ports))
            choices.Add(new("Port Explorer", "Inspect local TCP listeners",
                WhileEnabled(DesktopFeature.Ports, () => ports.ShowAsync())));
        choices.Add(new("Watch this terminal…", "Notify when a condition is met", tools.Watch));
        if (Enabled(DesktopFeature.OutputComparison))
            choices.Add(new("Compare output…", "Compare commands or panes",
                WhileEnabled(DesktopFeature.OutputComparison, tools.Compare)));
        choices.Add(new("Scratchpad", "Session notes", () => notes.ShowAsync()));
        return picker.ShowAsync("Context actions", choices, active.Capture());
    }

    internal async Task ReviewGitAsync(string? commit, TerminalLocation? source = null)
    {
        var current = active.Capture();
        var folder = source is null ? panes.ActivePane?.Footer.LastFolder : Path.GetDirectoryName(source.Path);
        if (string.IsNullOrEmpty(folder)) folder = await dialogs.PickFolderAsync("Choose a Git repository");
        if (folder is null || !current() || !await dialogs.ConfirmAsync("Git Lens",
            $"Run Git in this trusted folder?\n\n{folder}\n\n{commit ?? source?.Display}", "Inspect", ConfirmationKind.Neutral)
            || !current()) return;
        try
        {
            var title = commit is null ? "Git blame · HEAD" : $"Git · {commit}";
            var result = await PreviewRead.RunAsync(dialogs, title, $"Reading Git history · {Path.GetFileName(folder)}…",
                Task.Run(() => GitLens.ReadAsync(folder, commit, source?.Path, source?.Line)), current);
            if (result is not null && current()) await picker.InspectAsync(title, result);
        }
        catch (Exception ex) when (FileLocations.CanReport(ex)) { notices.Refuse(ex.Message); }
    }
}

internal sealed record LocationCommands(Func<SessionController, string?> Blocker, Func<IPaneHandle?> Pane,
    Func<IPaneHandle, TerminalLocation, TerminalPathActions> Commands, Func<TerminalView, Task> Find);

internal sealed record ToolCommands(Func<Task> Speech, Func<Task> Basket, Func<Task> Recent,
    Func<Task> Watch, Func<Task> Compare, Func<Task> Diagnostics, Func<Task> SaveRecipe, Func<Task> StartRecipe);
