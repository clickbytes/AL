using Avalonia.Controls;
using Avalonia.Input;

namespace AL.Desktop;

internal sealed class FileMenu(FileBrowser browser, INotices notices, FileBasket basket,
    FileLocations locations, FolderTerminals terminals, Func<Handoff, Task> send, Func<FileAvailability> availability,
    Func<ScreenOptionsMenu> createMenu, Func<Avalonia.Input.Platform.IClipboard?> getClipboard,
    FileIntegrations integrations)
{
    private FilesView View => browser.View;

    internal IEnumerable<WorkspaceCommand> CommandsForFiles()
    {
        if (!browser.Enabled || !browser.Showing || View.Busy) return [];
        var context = View.Context;
        var target = browser.Capture();
        var access = browser.CaptureAccess();
        var marked = View.SelectedPaths(true);
        var paths = View.SelectedPaths();
        var hidden = View.HiddenMarks;
        bool SamePanel() => browser.Showing && context == View.Context && target();
        bool Current() => !View.Busy && SamePanel();
        bool SameSelection() => SamePanel() && hidden == View.HiddenMarks && paths.SequenceEqual(View.SelectedPaths());
        return FileCommands.For(context, availability(), Run, Current, View.CanRename)
            .Concat(ExtraCommands())
            .Concat(integrations.Commands(context, paths, hidden, SameSelection, access, View, send));

        Task Run(FileAction action) => action switch
        {
            FileAction.Find => View.FindHereAsync(),
            FileAction.OpenOther => View.OpenOtherAsync(),
            FileAction.Rename when View.CanRename => View.RenameAsync(),
            FileAction.Rename => Task.CompletedTask,
            FileAction.Properties => View.PropertiesAsync(),
            FileAction.Compare => View.CompareAsync(),
            _ => View.ExecuteAsync(() => RunFileCommandAsync(context, action, SamePanel))
        };

        IEnumerable<WorkspaceCommand> ExtraCommands()
        {
            if (!hidden && !context.Recursive && marked.Length > 0 && marked.Length == paths.Length)
                yield return new WorkspaceCommand("Add to file basket", "", () => View.ExecuteAsync(() => basket.AddToBasketAsync(marked)),
                    "collect", PaletteCategory.Files, $"{marked.Length} files", Id: "files.collect")
                    .When(() => Current() && marked.SequenceEqual(View.SelectedPaths(true)));
            if (!hidden && paths.Length > 0 && (!context.Recursive || paths.Length == 1))
                yield return new WorkspaceCommand("Send paths to…", "", () => send(Handoff.Files(paths) with { StillAllowed = access }),
                    "send to agent scratchpad", PaletteCategory.Files, paths[0], Id: "files.send")
                    .When(() => !View.Busy && SameSelection());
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
        var groups = new Dictionary<string, MenuItem>();
        foreach (var command in commands)
        {
            var icon = CommandPalette.CommandIcon(command);
            var group = FileIntegrations.MenuGroup(command.Id);
            MenuItem item;
            if (group is null) item = menu.AddAction(command.Title, icon, command.UnavailableReason is null);
            else
            {
                if (!groups.TryGetValue(group, out var parent)) groups[group] = parent = menu.AddAction(group, icon);
                item = new MenuItem
                {
                    Header = command.Title, Icon = WorkspaceStyle.Icon(icon), IsEnabled = command.UnavailableReason is null
                };
                parent.Items.Add(item);
            }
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

    private async Task RunFileCommandAsync(FileContext context, FileAction action, Func<bool> current)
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
                await locations.RunFolderActionAsync(context.Here!, action, current);
                break;
        }
    }
}
