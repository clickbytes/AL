namespace AL.Desktop;

internal sealed record TerminalPathActions(WorkspaceCommand? Open, IReadOnlyList<WorkspaceCommand> Common,
    IReadOnlyList<WorkspaceCommand> More);

internal sealed record PrintedPathActions(Func<FileAvailability> Availability, Func<TerminalLocation, Task> Review,
    Func<Handoff, Task> Send);

/// <summary>Actions on a printed path stay with the pane and navigation revision that offered them.</summary>
internal sealed class PrintedPaths(IActivePane active, IPanes panes, CommandScope scope, WindowNavigationState navigation,
    WorkspaceToolHost tools, IDialogs dialogs, INotices notices, FileLocations files, PrintedPathActions actions)
{
    internal TerminalPathActions CommandsForLocation(IPaneHandle pane, TerminalLocation printed)
    {
        var captured = new CommandTarget(pane.Controller, pane.PaneId, navigation.Revision);
        var available = actions.Availability();
        var reason = RemoteLocationBlocker(pane.Controller);
        var access = files.CaptureAccess();
        var common = new List<WorkspaceCommand>();
        if (files.Enabled)
            common.Add(Command("Reveal in Files", () => ResolveAsync(printed, Reveal, access), reason).When(access));
        common.Add(Command("Copy path", () => pane.Terminal.CopyAsync(printed.Path)));
        if (printed.Line.HasValue)
        {
            common.Add(Command("Copy path with line number", () => pane.Terminal.CopyAsync(printed.Display)));
            common.Add(Command("Git blame at line", () => ResolveAsync(printed,
                (file, _) => actions.Review(file)), reason));
            common.Add(Command("Ask an agent about this line…", () => ResolveAsync(printed,
                (file, _) => actions.Send(new($"Please review {file.Display} and explain this line."))), reason));
        }
        return new(files.Enabled ? Command(printed.Line is { } line ? $"Preview at line {line}" : "Preview file or browse folder",
                () => ResolveAsync(printed, files.OpenLocationAsync, access), reason).When(access) : null, common,
            [
                Action("Open terminal here", FileAction.Terminal, available.Terminal),
                Action("Split terminal here", FileAction.Split, available.Split),
                Action("New session here…", FileAction.Session, available.Session),
                Action("Start agent here…", FileAction.Agent, available.Agent),
                Action("Open in Windows Explorer", FileAction.Explorer),
                Action("Edit file in Notepad", FileAction.Edit),
                Command("Insert path into terminal", () => ResolveAsync(printed, (location, _) =>
                    pane.Terminal.InsertPathsAsync([location.Path])), reason ??
                    (captured.Writer is null || !pane.Terminal.CanWrite ? CommandAvailability.ReadOnly : null))
            ]);

        Task Reveal(TerminalLocation location, bool folder)
        {
            files.RevealLocation(location, folder);
            return Task.CompletedTask;
        }

        WorkspaceCommand Action(string title, FileAction action, string? blocker = null) =>
            Command(title, () => ResolveAsync(printed, (location, folder) =>
                files.RunLocationActionAsync(location, folder, action)), reason ?? blocker);

        WorkspaceCommand Command(string title, Func<Task> run, string? blocker = null) =>
            new(title, "", () =>
            {
                if (blocker is not null) { notices.Refuse(blocker); return Task.CompletedTask; }
                if (!scope.Available || tools.IsVisible ||
                    captured.Blocker(pane.Controller, pane.PaneId, navigation.Revision, scope.Closing) is not null ||
                    (active.Terminal != pane.Terminal && !pane.Activate()) || active.Terminal != pane.Terminal)
                {
                    notices.Refuse(CommandAvailability.Outdated);
                    return Task.CompletedTask;
                }
                return run();
            }, Target: printed.Display, UnavailableReason: blocker);
    }

    internal static string? RemoteLocationBlocker(SessionController source) => source.Current?.Shell switch
    {
        null or "" => "The original terminal is unavailable. You can still copy this path.",
        "ssh" or "wsl" => "This path belongs to SSH or WSL. Copy it instead.",
        _ => null
    };

    // Dock problems and compiler diagnostics use the Files preview, unlike shell and copy actions.
    internal Task UsePathAsync(TerminalLocation printed, Func<TerminalLocation, bool, Task> preview) =>
        ResolveAsync(printed, preview, files.CaptureAccess());

    private async Task ResolveAsync(TerminalLocation printed, Func<TerminalLocation, bool, Task> run,
        Func<bool>? access = null)
    {
        if (RemoteLocationBlocker(active.Controller) is { } reason) { notices.Refuse(reason); return; }
        if (access is not null && !files.Enabled)
        {
            notices.Refuse("Enable Files and Quick Look in Settings to preview a local file.");
            return;
        }
        var target = active.Capture();
        bool current() => target() && access?.Invoke() != false;
        try
        {
            var path = printed.Path;
            string? full;
            if (LocalLocation.Absolute(path))
            {
                full = LocalLocation.Resolve(path);
                if (full is null) { notices.Refuse("Choose a valid local path."); return; }
            }
            else
            {
                var hint = panes.ActivePane?.Footer.LastFolder;
                full = await LocationFolderDialog.ResolveAsync(dialogs, path, hint,
                    () => dialogs.PickFolderAsync("Choose a base folder"));
                if (full is null) return;
                if (!current()) { notices.Refuse(CommandAvailability.Outdated); return; }
            }
            var isFolder = await Task.Run(() => LocalLocation.IsFolder(full));
            if (!current()) { notices.Refuse(CommandAvailability.Outdated); return; }
            if (isFolder && printed.Line.HasValue) { notices.Refuse("This location is a folder."); return; }
            await run(printed with { Path = full }, isFolder);
        }
        catch (Exception failure) when (FileLocations.CanReport(failure)) { notices.Refuse(failure.Message); }
    }

    internal async Task FindLocationsAsync(TerminalView view)
    {
        var current = active.Capture();
        var items = ScreenLocation.Collect(view.VisibleLocations());
        if (items.Count == 0) { notices.Post("No links or paths on this screen.", NoticeSeverity.Information); return; }
        var access = files.CaptureAccess();
        var blocker = RemoteLocationBlocker(active.Controller) ??
            (files.Enabled ? null : "Files and Quick Look is off. You can still copy this path.");
        var selection = await LocationPicker.ChooseAsync(dialogs, items, blocker);
        if (selection is null) return;
        if (!current() || view != active.Terminal) { notices.Refuse(CommandAvailability.Outdated); return; }
        var item = selection.Item;
        if (item.Hit.Link is { } link)
        {
            if (selection.Copy) await view.CopyLinkAsync(link);
            else await view.OpenLinkAsync(link);
        }
        else if (item.Hit.Location is { } path)
        {
            if (selection.Copy) await view.CopyAsync(path.Display);
            else if (!access()) notices.Refuse(CommandAvailability.Outdated);
            else await ResolveAsync(path, files.OpenLocationAsync, access);
        }
    }
}
