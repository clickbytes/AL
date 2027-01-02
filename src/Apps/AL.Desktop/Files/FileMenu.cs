using Avalonia.Controls;
using Avalonia.Input;

namespace AL.Desktop;

internal sealed class FileMenu(FileBrowser browser, INotices notices, FileBasket basket,
    FileLocations locations, FolderTerminals terminals, Func<Handoff, Task> send, Func<FileAvailability> availability,
    Func<ScreenOptionsMenu> createMenu, Func<Avalonia.Input.Platform.IClipboard?> getClipboard)
{
    private FilesView View => browser.View;

    internal IEnumerable<WorkspaceCommand> CommandsForFiles()
    {
        if (!browser.Enabled || !browser.Showing || View.Busy) return [];
        var context = View.Context;
        var target = browser.Capture();
        bool Current() => browser.Showing && !View.Busy && context == View.Context && target();
        var marked = View.SelectedPaths(true);
        var paths = View.SelectedPaths();
        return FileCommands.For(context, availability(),
            action => View.ExecuteAsync(() => RunFileCommandAsync(context, action)), Current)
            .Concat(ExtraCommands());

        IEnumerable<WorkspaceCommand> ExtraCommands()
        {
            if (marked.Length > 0)
                yield return new WorkspaceCommand("Add to file basket", "", () => View.ExecuteAsync(() => basket.AddToBasketAsync(marked)),
                    "collect", PaletteCategory.Files, $"{marked.Length} files", Id: "files.collect")
                    .When(() => Current() && marked.SequenceEqual(View.SelectedPaths(true)));
            if (paths.Length > 0)
                yield return new WorkspaceCommand("Send paths to…", "", () => send(Handoff.Files(paths) with { StillAllowed = browser.CaptureAccess() }),
                    "send to agent scratchpad", PaletteCategory.Files, paths[0], Id: "files.send")
                    .When(() => Current() && paths.SequenceEqual(View.SelectedPaths()));
            yield return new WorkspaceCommand("File basket", "", basket.ShowBasketAsync, "copy files", PaletteCategory.Files,
                Id: "tools.basket").When(Current);
            yield return new WorkspaceCommand("Recent folders", "", basket.RecentFoldersAsync, "directories", PaletteCategory.Files,
                Id: "tools.recent").When(Current);
        }
    }

    internal void ShowFilesMenu(Control anchor, bool pointer)
    {
        var commands = CommandsForFiles().ToArray();
        if (commands.Length == 0) return;
        var menu = createMenu();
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
                if (!command.Current()) { notices.Refuse(CommandAvailability.Outdated); return; }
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
                await terminals.OpenFolderSplitAsync(context.Right!, context.Left!);
                break;
            case FileAction.CopyPath:
                LocalFiles.CheckFolder(context.Here!);
                if (getClipboard() is not { } clipboard) { notices.Refuse("Clipboard is unavailable."); break; }
                await clipboard.SetTextAsync(context.PathToCopy!);
                notices.Post("Path copied.", NoticeSeverity.Success);
                break;
            case FileAction.Preview:
                await View.ViewAsync();
                break;
            case FileAction.Edit:
                await View.EditAsync();
                break;
            default:
                LocalFiles.CheckFolder(context.Here!);
                await locations.RunFolderActionAsync(context.Here!, action);
                break;
        }
    }
}
