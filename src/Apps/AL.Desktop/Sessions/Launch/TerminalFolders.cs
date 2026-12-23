using System.Globalization;
using AL.Session.Contracts;
using AL.Workspaces;

namespace AL.Desktop;

// A prompt can be forged. Only offer the path as a suggestion for explicit review.
internal static class TerminalFolders
{
    internal static string? Suggest(string shell, TerminalFrame? frame, bool allowWrap = false)
    {
        if (frame is not { Alternate: false, CursorVisible: true, Gap: false } ||
            frame.CursorRow < 0 || frame.CursorRow >= frame.Rows || frame.Columns is < 4 or > 4096 ||
            frame.CursorColumn < (allowWrap ? 0 : 4) || frame.CursorColumn >= frame.Columns) return null;
        var row = frame.History.Length + frame.CursorRow;
        var line = TerminalGrid.Copy(frame, new(new(row, 0), new(row, frame.Columns - 1)));
        var prompt = KnownShells.Find(shell)?.Prompt ?? ShellPrompt.None;
        if (prompt == ShellPrompt.None) return null;
        var powershell = prompt == ShellPrompt.PowerShell;
        if (TerminalGrid.Cells(line).Sum(cell => cell.Width) + (powershell ? 1 : 0) != frame.CursorColumn) return null;
        bool StartsPrompt() => powershell ? line.StartsWith("PS ", StringComparison.Ordinal)
            : line.Length >= 3 && line[1] == ':' && line[2] == '\\';
        // Adjacent full rows are only a display hint. Recovery still requires a single-line prompt.
        if (allowWrap && (line.EndsWith('>') || line.Length == 0))
        {
            for (int n = 0; !StartsPrompt() && n < 8 && row > frame.History.Length && line.Length < 4096; n++)
            {
                row--;
                var prior = TerminalGrid.Copy(frame, new(new(row, 0), new(row, frame.Columns - 1)));
                if (TerminalGrid.Cells(prior).Sum(cell => cell.Width) != frame.Columns) return null;
                line = prior + line;
            }
        }
        if (!line.EndsWith('>') || !StartsPrompt()) return null;
        var path = line[(powershell ? 3 : 0)..^1];
        return IsPath(path) ? path : null;
    }

    /// <summary>
    /// For a folder that the user then confirms: the visible prompt, else what the terminal reports. A program can
    /// forge the report, so recovery never stores it.
    /// </summary>
    internal static async Task<string?> SuggestAsync(string shell, TerminalFrame? frame,
        Func<Task<TerminalPrompts?>> read) =>
        Suggest(shell, frame) ?? ((await read())?.Folder is { } reported && IsPath(reported) ? reported : null);

    private static bool IsPath(string path) =>
        path.Length is >= 3 and <= TerminalPrompts.FolderLimit && char.IsAsciiLetter(path[0]) && path[1] == ':' &&
        path[2] == '\\' && path.AsSpan(2).IndexOfAny(":\"<>|?*") < 0 &&
        !path.Any(c => char.GetUnicodeCategory(c) is UnicodeCategory.Control or UnicodeCategory.Format or
            UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator);

    internal static bool Save(TerminalArchiveStore store, WorkspaceSessionLink link, string path)
    {
        if (!RecoveryFolder.IsAvailable(path)) return false;
        store.Save(link.SessionId, $"{link.OwnerGeneration:N}\n{path}");
        return true;
    }

    internal static string Resolve(TerminalArchiveStore store, WorkspaceSessionLink? link, string configured)
    {
        if (configured.Length > 0 || link is null) return configured;
        var prefix = $"{link.OwnerGeneration:N}\n";
        if (store.Read(link.SessionId)?.Text is not { } value || !value.StartsWith(prefix, StringComparison.Ordinal))
            return "";
        var folder = value[prefix.Length..];
        return RecoveryFolder.IsAvailable(folder) ? folder : "";
    }

    internal static Task<string> ResolveAsync(WorkspaceSessionLink? link, string configured) => Task.Run(() =>
    {
        try { return Resolve(WorkspaceStorage.Folders(), link, configured); }
        catch (Exception e) when (TerminalArchiveMaintenance.Expected(e)) { return configured; }
    });
}
