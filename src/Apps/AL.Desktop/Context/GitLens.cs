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

    internal static Task<string> RunAsync(string folder, CancellationToken token, params string[] arguments) =>
        ExecuteAsync(folder, token, arguments,
            async (output, deadline) => (await ReadBoundedAsync(output, deadline), false));

    /// <summary>
    /// Runs a command that ends each entry of its output with NUL and gives out one entry at a time, never a part of
    /// one. False when not all was read: the receiver had enough, or Git took too long after the first entries.
    /// </summary>
    internal static async Task<bool> ReadEntriesAsync(string folder, CancellationToken token, Func<string, bool> take,
        params string[] arguments)
    {
        var end = await ExecuteAsync(folder, token, arguments, async (output, deadline) =>
        {
            var reached = await SplitAsync(output, take, token, deadline);
            return (reached, reached == OutputEnd.Left);
        });
        return end == OutputEnd.Torn ? throw new IOException("Incomplete Git output. Refresh to read it again.")
            : end == OutputEnd.Reached;
    }

    // Reached the end, left early, or the output stops in the middle of an entry.
    private enum OutputEnd { Reached, Left, Torn }

    private static async Task<OutputEnd> SplitAsync(StreamReader output, Func<string, bool> take,
        CancellationToken caller, CancellationToken deadline)
    {
        const int longest = 64 * 1024;
        var entry = new StringBuilder();
        var buffer = new char[8192];
        var taken = false;
        try
        {
            while (await output.ReadAsync(buffer, deadline) is > 0 and var count)
            {
                var start = 0;
                int end;
                while ((end = Array.IndexOf(buffer, '\0', start, count - start)) >= 0)
                {
                    entry.Append(buffer, start, end - start);
                    taken = true;
                    if (!take(entry.ToString())) return OutputEnd.Left;
                    entry.Clear();
                    start = end + 1;
                }
                entry.Append(buffer, start, count - start);
                if (entry.Length > longest) throw new IOException("Git returned a path that is too long.");
            }
        }
        // The first entries are still worth showing when the rest takes too long.
        catch (OperationCanceledException) when (taken && !caller.IsCancellationRequested) { return OutputEnd.Left; }
        return entry.Length == 0 ? OutputEnd.Reached : OutputEnd.Torn;
    }

    /// <param name="read">Reads the output. Stop ends Git without waiting for the rest and its exit code.</param>
    private static async Task<T> ExecuteAsync<T>(string folder, CancellationToken token, string[] arguments,
        Func<StreamReader, CancellationToken, Task<(T Value, bool Stop)>> read)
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
            var errors = ReadBoundedAsync(process.StandardError, deadline.Token);
            var (value, stop) = await read(process.StandardOutput, deadline.Token);
            if (stop) return value;
            await Task.WhenAll(errors, process.WaitForExitAsync(deadline.Token));
            if (process.ExitCode != 0) throw new IOException((await errors).Trim() is { Length: > 0 } message
                ? message : "Git could not read this folder.");
            return value;
        }
        catch (OperationCanceledException)
        {
            token.ThrowIfCancellationRequested();
            throw new IOException("Git did not respond in time.");
        }
        finally
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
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
