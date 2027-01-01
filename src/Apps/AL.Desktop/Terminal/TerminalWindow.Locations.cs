namespace AL.Desktop;

internal sealed record TerminalPathActions(WorkspaceCommand Open, IReadOnlyList<WorkspaceCommand> Common,
    IReadOnlyList<WorkspaceCommand> More);

internal sealed partial class TerminalWindow
{
    private TerminalPathActions CommandsForLocation(IPaneHandle pane, TerminalLocation printed)
    {
        var captured = new CommandTarget(pane.Controller, pane.PaneId, navigation.Revision);
        var available = LocationAvailability();
        var reason = RemoteLocationBlocker(pane.Controller);
        var common = new List<WorkspaceCommand>
        {
            Command("Reveal in Files", () => UsePathAsync(printed, Reveal), reason),
            Command("Copy path", () => pane.Terminal.CopyAsync(printed.Path))
        };
        if (printed.Line.HasValue)
        {
            common.Add(Command("Copy path with line number", () => pane.Terminal.CopyAsync(printed.Display)));
            common.Add(Command("Git blame at line", () => UsePathAsync(printed,
                (file, _) => ReviewGitAsync(null, file)), reason));
            common.Add(Command("Ask an agent about this line…", () => UsePathAsync(printed,
                (file, _) => SendToAsync(new($"Please review {file.Display} and explain this line."))), reason));
        }
        return new(Command(printed.Line is { } line ? $"Preview at line {line}" : "Preview file or browse folder",
                () => UsePathAsync(printed, OpenLocationAsync), reason), common,
            [
                Action("Open terminal here", FileAction.Terminal, available.Terminal),
                Action("Split terminal here", FileAction.Split, available.Split),
                Action("New session here…", FileAction.Session, available.Session),
                Action("Start agent here…", FileAction.Agent, available.Agent),
                Action("Open in Windows Explorer", FileAction.Explorer),
                Action("Edit file in Notepad", FileAction.Edit),
                Command("Insert path into terminal", () => UsePathAsync(printed, (location, _) =>
                    pane.Terminal.InsertPathsAsync([location.Path])), reason ??
                    (captured.Writer is null || !pane.Terminal.CanWrite ? CommandAvailability.ReadOnly : null))
            ]);

        Task Reveal(TerminalLocation location, bool folder)
        {
            RevealLocation(location, folder);
            return Task.CompletedTask;
        }

        WorkspaceCommand Action(string title, FileAction action, string? blocker = null) =>
            Command(title, () => UsePathAsync(printed, (location, folder) =>
                RunLocationActionAsync(location, folder, action)), reason ?? blocker);

        WorkspaceCommand Command(string title, Func<Task> run, string? blocker = null) =>
            new(title, "", () =>
            {
                if (blocker is not null) { Refuse(blocker); return Task.CompletedTask; }
                if (!CommandsAvailable || tools.IsVisible ||
                    captured.Blocker(pane.Controller, pane.PaneId, navigation.Revision, closing) is not null ||
                    (ActiveTerminal != pane.Terminal && !pane.Activate()) || ActiveTerminal != pane.Terminal)
                {
                    Refuse(CommandAvailability.Outdated);
                    return Task.CompletedTask;
                }
                return run();
            }, Target: printed.Display, UnavailableReason: blocker);
    }

    private static string? RemoteLocationBlocker(SessionController source) => source.Current?.Shell switch
    {
        null or "" => "The original terminal is unavailable. You can still copy this path.",
        "ssh" or "wsl" => "This path belongs to SSH or WSL. Copy it instead.",
        _ => null
    };

    private async Task UsePathAsync(TerminalLocation printed, Func<TerminalLocation, bool, Task> run)
    {
        if (RemoteLocationBlocker(ActiveController) is { } reason) { Refuse(reason); return; }
        var current = CaptureLocationTarget();
        try
        {
            var path = printed.Path;
            string? full;
            if (LocalLocation.Absolute(path))
            {
                full = LocalLocation.Resolve(path);
                if (full is null) { Refuse("Choose a valid local path."); return; }
            }
            else
            {
                var hint = (ActivePane?.Footer ?? primaryFooter).LastFolder;
                full = await LocationFolderDialog.ResolveAsync(Dialogs, path, hint,
                    () => Dialogs.PickFolderAsync("Choose a base folder"));
                if (full is null) return;
                if (!current()) { Refuse(CommandAvailability.Outdated); return; }
            }
            var isFolder = await Task.Run(() => LocalLocation.IsFolder(full));
            if (!current()) { Refuse(CommandAvailability.Outdated); return; }
            if (isFolder && printed.Line.HasValue) { Refuse("This location is a folder."); return; }
            await run(printed with { Path = full }, isFolder);
        }
        catch (Exception failure) when (LocationFailure(failure)) { Refuse(failure.Message); }
    }

    private async Task FindLocationsAsync(TerminalView view)
    {
        var current = CaptureLocationTarget();
        var items = ScreenLocation.Collect(view.VisibleLocations());
        if (items.Count == 0) { Notify("No links or paths on this screen.", NoticeSeverity.Information); return; }
        var selection = await LocationPicker.ChooseAsync(Dialogs, items, RemoteLocationBlocker(ActiveController));
        if (selection is null) return;
        if (!current() || view != ActiveTerminal) { Refuse(CommandAvailability.Outdated); return; }
        var item = selection.Item;
        if (item.Hit.Link is { } link)
        {
            if (selection.Copy) await view.CopyLinkAsync(link);
            else await view.OpenLinkAsync(link);
        }
        else if (item.Hit.Location is { } path)
        {
            if (selection.Copy) await view.CopyAsync(path.Display);
            else await UsePathAsync(path, OpenLocationAsync);
        }
    }
}
