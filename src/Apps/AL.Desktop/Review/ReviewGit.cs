namespace AL.Desktop;

internal sealed record ReviewChange(string Code, string Path, string? Previous = null)
{
    internal string Title => Previous is null ? Path : $"{Previous} → {Path}";
    internal bool Conflict => Code is "DD" or "AU" or "UD" or "UA" or "DU" or "AA" or "UU";
    internal bool Staged => !Conflict && Code[0] is not (' ' or '?');
    internal bool Modified => !Conflict && Code[1] is not (' ' or '?');
    internal string State => Conflict ? "Conflict" : Code == "??" ? "New file" :
        Staged && Modified ? "Staged + unstaged" : Staged ? "Staged" : "Unstaged";
}

/// <param name="Changes">The first changes. A repository can have far more than a person reads.</param>
/// <param name="Omitted">How many more were counted.</param>
/// <param name="Cut">The count stopped before Git's list ended.</param>
internal sealed record ReviewStatus(string Root, string Branch, ReviewChange[] Changes, int Omitted, bool Cut,
    bool Conflicted)
{
    internal string Count => $"{Changes.Length + Omitted:N0}{(Cut ? "+" : "")}";
    internal string Summary => Changes.Length == 0 && !Cut ? "Clean" :
        $"{Count} changes{(Conflicted ? " · conflicts" : "")}";

    /// <summary>The line that says what the list leaves out, or null when it holds everything.</summary>
    internal string? Missing => Cut ? $"The list is cut. It shows the first {Changes.Length:N0} changes." :
        Omitted > 0 ? $"{Omitted:N0} more changes are not listed. The first {Changes.Length:N0} are shown." : null;
}

/// <summary>Porcelain v1 -z preserves spaces, Unicode and both sides of a rename.</summary>
internal static class ReviewGit
{
    internal const int ShownChanges = 2000;
    internal const int CountedChanges = 100_000;

    internal static async Task<ReviewStatus> ReadAsync(string folder, CancellationToken stop)
    {
        var top = await GitLens.RunAsync(folder, stop, "rev-parse", "--show-toplevel");
        var root = Path.GetFullPath(top.TrimEnd('\r', '\n'));
        LocalFiles.CheckFolder(root);
        var status = new GitStatusEntries(root, ShownChanges, CountedChanges);
        var complete = await GitLens.ReadEntriesAsync(root, stop, status.Add, "status", "--porcelain=v1", "--branch",
            "-z", "--untracked-files=all", "--ignore-submodules=all", "--find-renames");
        return status.Status(complete);
    }

    internal static async Task<string> PreviewAsync(ReviewStatus status, ReviewChange change, CancellationToken stop)
    {
        var root = status.Root;
        if (change.Code == "??")
        {
            var path = LocalLocation.Resolve(change.Path, root) ?? throw new IOException("Invalid local path.");
            var prefix = Path.EndsInDirectorySeparator(root) ? root : root + Path.DirectorySeparatorChar;
            if (!path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) throw new IOException("Path outside this project.");
            LocalFiles.CheckFile(path);
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            var buffer = new char[32769];
            var count = await reader.ReadBlockAsync(buffer, stop);
            if (Array.IndexOf(buffer, '\0', 0, count) >= 0) return "Binary file · no text preview.";
            return new string(buffer, 0, Math.Min(count, 32768)) + (count > 32768 ? "\n… Preview limited to 32K characters." : "");
        }
        List<string> parts = [];
        if (change.Staged) parts.Add("STAGED\n" + await DiffAsync(true));
        if (change.Modified || change.Conflict)
            parts.Add((change.Conflict ? "CONFLICT\n" : "UNSTAGED\n") + await DiffAsync(false));
        return string.Join("\n", parts);

        async Task<string> DiffAsync(bool staged)
        {
            var args = new List<string> { "diff", "--no-ext-diff", "--no-textconv", "--no-color", "--find-renames",
                "--ignore-submodules=all" };
            if (staged) args.Add("--cached");
            args.Add("--");
            if (change.Previous is not null) args.Add(change.Previous);
            args.Add(change.Path);
            var diff = await GitLens.RunAsync(root, stop, [.. args]);
            return diff.Length > 0 ? diff : "No patch available. Refresh to check for changes.";
        }
    }
}
