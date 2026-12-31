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

internal sealed record ReviewStatus(string Root, string Branch, ReviewChange[] Changes)
{
    internal string Summary => Changes.Length == 0 ? "Clean" :
        Changes.Any(c => c.Conflict) ? $"{Changes.Length} changes · conflicts" : $"{Changes.Length} changes";
}

/// <summary>Porcelain v1 -z preserves spaces, Unicode and both sides of a rename.</summary>
internal static class ReviewGit
{
    internal static async Task<ReviewStatus> ReadAsync(string folder, CancellationToken stop)
    {
        var top = await GitLens.RunAsync(folder, stop, "rev-parse", "--show-toplevel");
        var root = Path.GetFullPath(top.TrimEnd('\r', '\n'));
        LocalFiles.CheckFolder(root);
        var status = await GitLens.RunAsync(root, stop, "status", "--porcelain=v1", "--branch", "-z",
            "--untracked-files=all", "--ignore-submodules=all", "--find-renames");
        return Parse(root, status);
    }

    internal static ReviewStatus Parse(string root, string status)
    {
        var entries = status.Split('\0');
        if (entries.Length < 2 || !entries[0].StartsWith("## ", StringComparison.Ordinal) || entries[^1].Length > 0)
            throw new IOException("Incomplete Git status. Check the repository size and refresh.");
        var branch = entries[0][3..].Split("...", 2)[0];
        var changes = new List<ReviewChange>();
        for (var i = 1; i < entries.Length - 1; i++)
        {
            var entry = entries[i];
            if (entry.Length < 4 || entry[2] != ' ') throw new IOException("Malformed Git status entry.");
            var code = entry[..2];
            string? before = null;
            if (code.IndexOfAny(['C', 'R']) >= 0)
            {
                if (++i >= entries.Length - 1 || entries[i].Length == 0) throw new IOException("Incomplete Git rename.");
                before = entries[i];
            }
            changes.Add(new(code, entry[3..], before));
        }
        return new(root, branch, [.. changes]);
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
