namespace AL.Desktop;

/// <summary>A command never re-reads its destination from the other panel after a prompt.</summary>
internal sealed record FileContext(string? Left, string? Right, bool OnLeft, FileEntry? Row, bool Recursive = false)
{
    internal string? Here => Row switch
    {
        { IsParent: false, IsFolder: true } => Row.Path,
        { IsParent: false, IsFolder: false } when Recursive => Path.GetDirectoryName(Row.Path),
        _ => OnLeft ? Left : Right
    };
    internal string? PathToCopy => Row is { IsParent: false } ? Row.Path : Here;
    internal bool HasBoth => Left is not null && Right is not null;
}

internal enum FileAction { Terminal, Split, Session, Agent, Both, Explorer, CopyPath, Preview, Edit, Find, OpenOther, Rename, Properties, Compare }

internal sealed record FileAvailability(string? Terminal, string? Split, string? Session, string? Agent, string? Both);

/// <summary>One set of commands for the full palette and the short menu.</summary>
internal static class FileCommands
{
    internal static IEnumerable<WorkspaceCommand> For(FileContext context, FileAvailability availability,
        Func<FileAction, Task> run, Func<bool> current, bool canRename = true)
    {
        if (context.Here is not { } folder) yield break;
        yield return Command(FileAction.Terminal, "Open terminal here", folder, "shell screen", availability.Terminal, "Alt+Enter");
        yield return Command(FileAction.Split, "Split terminal here", folder, "shell right pane", availability.Split);
        yield return Command(FileAction.Session, "New session here…", folder, "create named terminal", availability.Session);
        yield return Command(FileAction.Agent, "Start agent here…", folder, "codex claude account", availability.Agent);
        yield return Command(FileAction.Both, "Open both folders in split terminals",
            $"{context.Left}  |  {context.Right}", "left right panes side by side",
            context.HasBoth ? availability.Both : "Open a folder in each panel first.");
        yield return Command(FileAction.Explorer, "Open in Windows Explorer", folder, "show folder");
        yield return Command(FileAction.CopyPath, "Copy path", context.PathToCopy!, "clipboard");
        if (context.Row is { IsFolder: false } file)
        {
            yield return Command(FileAction.Preview, "Preview file", file.Path, "view text", shortcut: "F3");
            yield return Command(FileAction.Edit, "Edit in Notepad", file.Path, "text file",
                context.Recursive ? "Show the file in its folder before editing." : null, "F4");
        }
        yield return Command(FileAction.Find, "Find in folder…", folder, "search subfolders");
        yield return Command(FileAction.OpenOther, "Open in other panel", folder, "other side reveal");
        yield return Command(FileAction.Compare, "Compare folders…", $"{context.Left}  |  {context.Right}", "diff both panels",
            context.HasBoth ? null : "Open a folder in each panel first.");
        if (context.Row is { IsParent: false } selected)
        {
            yield return Command(FileAction.Rename, "Rename…", selected.Path, "change name",
                context.Recursive ? "Show the item in its folder before renaming." :
                canRename ? null : "Clear marks and choose one item.", "F2");
            yield return Command(FileAction.Properties, "Properties", selected.Path, "file details size modified", shortcut: "Alt+P");
        }

        WorkspaceCommand Command(FileAction action, string title, string target, string aliases,
            string? blocked = null, string shortcut = "") =>
            new WorkspaceCommand(title, shortcut, () => blocked is null ? run(action) : Task.CompletedTask, aliases, PaletteCategory.Files,
                target, blocked, "files." + action.ToString().ToLowerInvariant()).When(current);
    }
}
