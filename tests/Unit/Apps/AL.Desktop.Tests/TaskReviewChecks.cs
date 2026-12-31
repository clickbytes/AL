using AL.Desktop;
using System.Diagnostics;

internal static class TaskReviewChecks
{
    internal static async Task RunAsync()
    {
        var board = new ReviewTasks();
        var original = board.Current;
        var note = new ReviewItem("Source", "line 1\nline 2");
        original.Add(note);
        original.Add(note);
        original.Add(new("Too large", new string('x', ReviewTask.MaxCharacters)));
        Check(original.Items.Count == 1 && board.Create("Second") && !board.Create("sECond"), "limits and duplicate task names");
        Check(board.Current.Items.Count == 0 && !board.Current.Format().Contains("line 1"), "task isolation");
        board.Choose(original);
        Check(new Handoff(board.Current.Format()).Inline().EndsWith("line 1 line 2"), "review before handoff");
        original.Remove(note);
        Check(original.Items.Count == 0, "remove captured text");

        var status = ReviewGit.Parse("root", "## HEAD (no branch)\0R  новая.cs\0old name.cs\0UU conflict\0");
        Check(status.Branch == "HEAD (no branch)" && status.Changes[0].Previous == "old name.cs" &&
            status.Changes[0].Path == "новая.cs" && status.Changes[1].Conflict, "detached, rename and conflict");
        try { ReviewGit.Parse("root", "## main\0R  to\0"); throw new Exception("Incomplete rename accepted."); }
        catch (IOException) { }
        await VerifyWithGitAsync();
        Console.WriteLine("PASS task review, isolated context, rename, conflict and Git status");
    }

    private static async Task VerifyWithGitAsync()
    {
        var git = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Git", "cmd", "git.exe");
        if (!File.Exists(git)) { Console.WriteLine("SKIPPED task review Git fixture. Git for Windows unavailable."); return; }
        var root = Directory.CreateTempSubdirectory("al-review-").FullName;
        try
        {
            await Git("init", "--template=", "-b", "trial");
            var inner = Directory.CreateDirectory(Path.Combine(root, "Łódź 1")).FullName;
            var clean = await ReviewGit.ReadAsync(inner, default);
            Check(clean.Root.Equals(root, StringComparison.OrdinalIgnoreCase) && clean.Changes.Length == 0, "discover root");
            var file = Path.Combine(inner, "-one 2.txt");
            File.WriteAllText(file, "first line\n");
            File.WriteAllBytes(Path.Combine(root, "image.bin"), [0, 1, 2]);
            await Git("add", "--", ".");
            File.AppendAllText(file, "second line\n");
            File.WriteAllText(Path.Combine(root, "new.txt"), "not staged");
            var status = await ReviewGit.ReadAsync(inner, default);
            Check(status.Changes.Length == 3 && status.Branch.Contains("trial"), "tracked and untracked status");
            var both = status.Changes.Single(c => c.Staged && c.Modified);
            var patch = await ReviewGit.PreviewAsync(status, both, default);
            Check(patch.Contains("+first line") && patch.Contains("+second line") && patch.Contains("UNSTAGED"),
                "separate staged and unstaged patches");
            var binary = status.Changes.Single(c => c.Path == "image.bin");
            Check((await ReviewGit.PreviewAsync(status, binary, default)).Contains("Binary"), "binary changes");
            var added = status.Changes.Single(c => c.Code == "??");
            Check(await ReviewGit.PreviewAsync(status, added, default) == "not staged", "new file preview");
            Check((await ReviewGit.ReadAsync(inner, default)).Changes.SequenceEqual(status.Changes), "read-only review");
            foreach (var blob in Directory.EnumerateFiles(Path.Combine(root, ".git", "objects"), "*", SearchOption.AllDirectories))
                File.SetAttributes(blob, FileAttributes.Normal);
            Directory.Delete(root, true);
        }
        catch
        {
            Console.Error.WriteLine("Review fixture retained at " + root);
            throw;
        }

        async Task Git(params string[] args)
        {
            var start = new ProcessStartInfo(git)
            {
                WorkingDirectory = root, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardError = true, RedirectStandardOutput = true
            };
            foreach (var key in start.Environment.Keys.Where(k => k.StartsWith("GIT_", StringComparison.OrdinalIgnoreCase)).ToArray())
                start.Environment.Remove(key);
            start.Environment["GIT_CONFIG_NOSYSTEM"] = "1";
            start.Environment["GIT_CONFIG_GLOBAL"] = "NUL";
            foreach (var arg in args) start.ArgumentList.Add(arg);
            using var process = Process.Start(start)!;
            await process.WaitForExitAsync();
            if (process.ExitCode != 0) throw new IOException(await process.StandardError.ReadToEndAsync());
        }
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
