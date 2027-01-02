namespace AL.Desktop;

/// <summary>Read a trusted local repository on demand. No Git operation runs while a menu is built.</summary>
internal sealed class FileGit(IDialogs dialogs, IToolPicker picker, IActivity activity)
{
    internal async Task<bool> ApproveAsync(FileContext context)
    {
        LocalFiles.CheckFolder(context.Here!);
        return await dialogs.ConfirmAsync("Read local Git data?",
            $"Use Git in the repository containing this folder?\n\n{context.Here}\n\n" +
            "Continue only if you trust this repository. Git can use configured filters. No commit or push will run.",
            "Read Git data", ConfirmationKind.Neutral);
    }

    internal async Task<ReviewStatus> ReadAsync(string folder)
    {
        using var busy = activity.Begin("Reading Git status…");
        return await Task.Run(() => ReviewGit.ReadAsync(folder, CancellationToken.None));
    }

    internal async Task ShowStatusAsync(ReviewStatus status, bool browse, Func<bool> current)
    {
        var summary = $"{status.Branch} · {status.Summary}";
        if (!browse || status.Changes.Length == 0)
        {
            await picker.InspectAsync("Git status", $"{status.Root}\n{summary}\n\n{Changes(status)}");
            return;
        }

        var choices = status.Changes.Select(change => new ToolChoice(change.Title, change.State,
            () => ShowChangeAsync(status, change, current))).ToArray();
        await picker.ShowAsync(summary, choices, current, status.Missing ?? "Filter changed files · Select to view changes");
    }

    private async Task ShowChangeAsync(ReviewStatus status, ReviewChange change, Func<bool> current)
    {
        if (!current()) return;
        string text;
        using (activity.Begin("Reading changes…"))
            text = await Task.Run(() => ReviewGit.PreviewAsync(status, change, CancellationToken.None));
        if (current()) await picker.InspectAsync(change.Title, string.IsNullOrWhiteSpace(text) ? "No patch available." : text);
    }

    internal static Dictionary<string, string> Badges(ReviewStatus status, string folder)
    {
        var badges = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var prefix = Path.TrimEndingDirectorySeparator(folder);
        if (!Path.EndsInDirectorySeparator(prefix)) prefix += Path.DirectorySeparatorChar;
        foreach (var change in status.Changes)
        {
            var path = LocalLocation.Resolve(change.Path, status.Root);
            if (path is null || !path.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
            badges[path] = change.Conflict ? "!" : change.Code == "??" ? "?" : change.Code.Trim();
            var slash = path.IndexOf(Path.DirectorySeparatorChar, prefix.Length);
            if (slash >= 0) badges.TryAdd(path[..slash], "…");
        }
        return badges;
    }

    internal static string Changes(ReviewStatus status)
    {
        var rows = string.Join('\n', status.Changes.Select(change => $"{change.State} · {change.Title}"));
        return status.Missing is { } missing ? missing + "\n" + rows : rows;
    }

    internal async Task ShowPathAsync(FileContext context, bool history, Func<bool> current)
    {
        var folder = context.Here!;
        var file = context.Row is { IsFolder: false } row ? row : null;
        if (file is not null) LocalFiles.CheckFile(file.Path);
        var path = file?.Name ?? ".";
        string text;
        using (activity.Begin(history ? "Reading Git history…" : "Reading Git diff…"))
        {
            if (history)
            {
                text = await GitLens.RunAsync(folder, default, "log", "-n", "30", "--no-show-signature",
                    "--no-ext-diff", "--no-textconv", "--no-color", "--format=%h %as %s", "--", path);
                if (string.IsNullOrWhiteSpace(text)) text = "No commits found for this location.";
            }
            else
            {
                var staged = await DiffAsync(true);
                if (!current()) return;
                var unstaged = await DiffAsync(false);
                text = string.IsNullOrWhiteSpace(staged + unstaged)
                    ? "No tracked changes. Use Changed files to preview a new file."
                    : $"STAGED\n{staged}\nUNSTAGED\n{unstaged}";
            }
        }
        if (current()) await picker.InspectAsync((history ? "Git history · " : "Git diff · ") + context.PathToCopy, text);

        Task<string> DiffAsync(bool cached)
        {
            string[] options = cached ? ["diff", "--cached"] : ["diff"];
            return GitLens.RunAsync(folder, default, [.. options, "--no-ext-diff", "--no-textconv",
                "--no-color", "--ignore-submodules=all", "--", path]);
        }
    }
}
