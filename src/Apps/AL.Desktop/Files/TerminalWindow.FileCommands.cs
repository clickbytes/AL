using Avalonia.Controls;
using Avalonia.Input;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private IEnumerable<WorkspaceCommand> CommandsForFiles()
    {
        if (!ShowingFiles || files.Busy) return [];
        var context = files.Context;
        var target = CapturePaletteTarget(ActiveViewId);
        bool Current() => ShowingFiles && !files.Busy && context == files.Context && target();
        var marked = files.SelectedPaths(true);
        var paths = files.SelectedPaths();
        return FileCommands.For(context, LocationAvailability(),
            action => files.ExecuteAsync(() => RunFileCommandAsync(context, action)), Current)
            .Concat(ExtraCommands());

        IEnumerable<WorkspaceCommand> ExtraCommands()
        {
            if (marked.Length > 0)
                yield return new WorkspaceCommand("Add to file basket", "", () => files.ExecuteAsync(() => AddToBasketAsync(marked)),
                    "collect", PaletteCategory.Files, $"{marked.Length} files", Id: "files.collect")
                    .When(() => Current() && marked.SequenceEqual(files.SelectedPaths(true)));
            if (paths.Length > 0)
                yield return new WorkspaceCommand("Send paths to…", "", () => SendToAsync(Handoff.Files(paths)),
                    "send to agent scratchpad", PaletteCategory.Files, paths[0], Id: "files.send")
                    .When(() => Current() && paths.SequenceEqual(files.SelectedPaths()));
            yield return new WorkspaceCommand("File basket", "", ShowBasketAsync, "copy files", PaletteCategory.Files,
                Id: "tools.basket").When(Current);
            yield return new WorkspaceCommand("Recent folders", "", RecentFoldersAsync, "directories", PaletteCategory.Files,
                Id: "tools.recent").When(Current);
        }
    }

    private FileAvailability LocationAvailability()
    {
        var layout = splitting || restoringMainSnapshot || importingScreen ? CommandAvailability.Busy : null;
        var shell = defaultShell ?? WorkspaceTabs.Preferred(controller.Shells);
        var terminalBlocker = LaunchBlocker ?? (shell is null || !ShellSelection.CanStart(shell, controller.Shells)
            ? "Choose an available shell first." : null);
        return new FileAvailability(terminalBlocker,
            terminalBlocker ?? layout ?? (CaptureSplit(WorkspaceAxis.Horizontal) is null ? NoRoomToSplit : null),
            terminalBlocker ?? (CanCreateWorkspace ? null : "A new session cannot be created now."),
            LaunchBlocker ?? (discoveringCli ? CommandAvailability.Busy :
                AgentAccounts.Shared.CommandProfiles().Count == 0 ? "Add an agent account first." : null),
            terminalBlocker ?? layout);
    }

    private void ShowFilesMenu(Control anchor, bool pointer)
    {
        var commands = CommandsForFiles().ToArray();
        if (commands.Length == 0) return;
        var menu = new ScreenOptionsMenu(new ThemeColors(terminal.ColorTheme), currentAppearance);
        var heading = new MenuItem { IsEnabled = false, Focusable = false };
        ScreenOptionsMenu.ShowTrimmed(heading, commands[0].Target);
        menu.Items.Add(heading);
        menu.Items.Add(new Separator());
        foreach (var command in commands)
        {
            var item = menu.AddAction(command.Title, CommandPalette.CommandIcon(command), command.UnavailableReason is null);
            if (command.Shortcut.Length > 0) item.InputGesture = KeyGesture.Parse(command.Shortcut);
            ToolTip.SetTip(item, command.UnavailableReason ?? command.Target);
            item.Click += (_, _) =>
            {
                if (!command.Current()) { Refuse(CommandAvailability.Outdated); return; }
                _ = UiCommand.RunAsync(command.Execute, command.Title);
            };
        }
        menu.ShowAt(anchor, pointer);
    }

    private async Task RunFileCommandAsync(FileContext context, FileAction action)
    {
        switch (action)
        {
            case FileAction.Both:
                await OpenFolderSplitAsync(context.Right!, context.Left!);
                break;
            case FileAction.CopyPath:
                LocalFiles.CheckFolder(context.Here!);
                if (Clipboard is not { } clipboard) { Refuse("Clipboard is unavailable."); break; }
                await clipboard.SetTextAsync(context.PathToCopy!);
                Notify("Path copied.", NoticeSeverity.Success);
                break;
            case FileAction.Preview:
                await files.ViewAsync();
                break;
            case FileAction.Edit:
                await files.EditAsync();
                break;
            default:
                LocalFiles.CheckFolder(context.Here!);
                await RunFolderActionAsync(context.Here!, action);
                break;
        }
    }

    private async Task OpenFolderSplitAsync(string right, string? left = null)
    {
        var shell = defaultShell ?? WorkspaceTabs.Preferred(controller.Shells);
        if (shell is null || LaunchBlocker is not null) { Refuse("Choose an available shell first."); return; }
        var target = CaptureSplit(WorkspaceAxis.Horizontal);
        var current = CaptureLocationTarget();
        var message = left is not null ? $"Open a new screen with two terminals?\n\nLeft    {left}\nRight  {right}"
            : $"Start a terminal to the right of the active pane in {right}?";
        if (!await ConfirmAsync("Split terminals", message, "Open", ConfirmationKind.Neutral)) return;
        if (!current()) { Refuse(CommandAvailability.Outdated); return; }
        LocalFiles.CheckFolder(right);
        if (left is not null)
        {
            LocalFiles.CheckFolder(left);
            using var opening = statusBar.Activity.Begin("Opening left folder · 1 of 2…");
            var first = await NewScreenAsync(shell, left);
            if (first is null) return;
            // Never install the second shell beside a different screen, even during a slow launch.
            target = CaptureSplit(WorkspaceAxis.Horizontal);
            if (target is null || controller.Current?.Id != first.Id || target.Screen != PrimaryViewId ||
                target.Layout.Panes.Count != 1 || target.Layout.Panes.Single().SessionId != first.Id || tools.IsVisible)
            {
                Refuse("The first terminal opened, but its screen changed. The second terminal was not started.");
                return;
            }
        }
        if (target is null) { Refuse(NoRoomToSplit); return; }
        await SplitAsync(target, PaneSplitStart.Shell(shell, target.Domain, Shells, right),
            reason => Refuse(left is null ? reason : $"Left terminal opened. Right terminal failed. {reason}"));
    }
}
