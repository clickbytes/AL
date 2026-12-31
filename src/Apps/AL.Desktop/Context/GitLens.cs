using System.Diagnostics;
using System.Text;

namespace AL.Desktop;

/// <summary>Run only a fixed read-only command using the installed Git, after folder review.</summary>
internal static class GitLens
{
    internal static async Task<string> ReadAsync(string folder, string? commit, string? file, int? line)
    {
        if (commit is not null && TextLenses.IsCommit(commit))
            return await RunAsync(folder, default, "show", "--no-ext-diff", "--no-textconv", "--no-renames", "--stat", "--patch", commit + "^{commit}", "--");
        if (file is null || line is not > 0) throw new IOException("Select a commit hash or source line.");
        LocalFiles.CheckFile(file);
        return await RunAsync(folder, default, "blame", "--no-textconv", "-L", $"{line},{line}", "HEAD", "--", Path.GetFileName(file));
    }

    internal static async Task<string> RunAsync(string folder, CancellationToken token, params string[] arguments)
    {
        token.ThrowIfCancellationRequested();
        LocalFiles.CheckFolder(folder);
        var git = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Git", "cmd", "git.exe");
        if (!File.Exists(git)) throw new IOException("Git for Windows was not found in Program Files.");
        var start = new ProcessStartInfo(git)
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = folder,
            RedirectStandardOutput = true, RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
        };
        start.Environment["GIT_TERMINAL_PROMPT"] = "0";
        start.Environment["GIT_NO_LAZY_FETCH"] = "1";
        foreach (var key in new[] { "GIT_DIR", "GIT_WORK_TREE", "GIT_INDEX_FILE" }) start.Environment.Remove(key);
        Add("--no-pager", "--no-optional-locks", "--literal-pathspecs", "-c", "core.fsmonitor=false",
            "-c", "log.showSignature=false", "-c", "color.ui=false");
        Add("-c", "core.commitGraph=false", "-c", "core.quotePath=false");
        Add(arguments);
        using var process = Process.Start(start) ?? throw new IOException("Git failed to start.");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(7));
        try
        {
            var output = ReadBoundedAsync(process.StandardOutput, deadline.Token);
            var errors = ReadBoundedAsync(process.StandardError, deadline.Token);
            await Task.WhenAll(output, errors, process.WaitForExitAsync(deadline.Token));
            if (process.ExitCode != 0) throw new IOException((await errors).Trim() is { Length: > 0 } message
                ? message : "Git could not read this folder.");
            return await output;
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            token.ThrowIfCancellationRequested();
            throw new IOException("Git did not respond in time.");
        }

        void Add(params string[] args)
        {
            foreach (var arg in args) start.ArgumentList.Add(arg);
        }
    }

    private static async Task<string> ReadBoundedAsync(StreamReader stream, CancellationToken token)
    {
        const int limit = 128 * 1024;
        var text = new StringBuilder();
        var buffer = new char[4096];
        while (await stream.ReadAsync(buffer, token) is > 0 and var count)
        {
            if (text.Length < limit) text.Append(buffer, 0, Math.Min(count, limit - text.Length));
        }
        if (text.Length == limit) text.Append("\n… Display limited to 128K characters.");
        return text.ToString();
    }
}
