namespace AL.Desktop;

/// <summary>One decision for mouse buttons and keyboard operations. Marks have priority over the cursor.</summary>
internal sealed record FileActionState(bool File, int Count, bool Folders, bool Hidden, bool Results,
    bool DestinationResults, string? Source, string? Destination, bool Left)
{
    internal static FileActionState From(FilePanel active, FilePanel other, bool left) => new(
        active.Current is { IsFolder: false },
        active.HasMarks ? active.MarkCount : active.Current is { IsParent: false } ? 1 : 0,
        active.HasMarks ? active.HasFolderMarks : active.Current is { IsFolder: true, IsParent: false },
        active.HiddenMarks, active.Recursive, other.Recursive, active.Folder, other.Folder, left);

    internal string Arrow => Left ? "→" : "←";
    private bool Same => Destination is not null && Source is not null &&
        string.Equals(Path.TrimEndingDirectorySeparator(Source), Path.TrimEndingDirectorySeparator(Destination),
            StringComparison.OrdinalIgnoreCase);
    private string? TransferBlocker => DestinationResults ? "Leave search results in the destination panel."
        : Same ? "Same folder · Choose another destination."
        : Destination is null ? "Open a destination folder." : null;

    internal string? Blocker(string key)
    {
        if (key == "Alt+Enter") return Source is null ? "Open a folder first." : null;
        if (key == "F3") return File ? null : "Choose a file to preview.";
        if (key == "Ctrl+Enter" && Results) return Count > 0 ? null : "Select a search result.";
        if (Results) return "Show the result in its folder first.";
        if (key == "F4") return File ? null : "Select a file to edit.";
        if (key == "F7") return Source is null ? "Choose a folder first." : null;
        if (Hidden) return "Clear the filter to review all marked items.";
        if (Count == 0) return "Choose a file or folder.";
        if (key == "F8" && (Count != 1 || Folders)) return "Delete one regular file at a time.";
        return key is "F5" or "F6" ? TransferBlocker : null;
    }

    internal string Hint => Results ? "Search results · Show in folder to transfer"
        : Hidden ? "Hidden marks · Clear the filter to review" : TransferBlocker ??
            (Count == 0 ? "Tab  Switch   Space  Mark   Ctrl+F  Find" :
                $"{Count} {(Count == 1 ? "item" : "items")} · {(Left ? "Left → Right" : "Right → Left")} · {Destination}");
}
