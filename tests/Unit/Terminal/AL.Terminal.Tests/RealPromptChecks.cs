using AL.Session.Contracts;
using AL.Terminal;

/// <summary>
/// The installed shells mark their prompts and report the folder, and look and behave as before. Git Bash uses a
/// temporary home.
/// </summary>
internal static class RealPromptChecks
{
    internal static async Task RunAsync()
    {
        using var limit = new CancellationTokenSource(CheckLimits.Hang * 3);
        var provider = new WindowsTerminalProvider();
        var root = Directory.CreateTempSubdirectory("al-prompt-");
        var folder = root.CreateSubdirectory("work " + Guid.NewGuid().ToString("N")[..8]);
        var target = folder.CreateSubdirectory("zażółć");
        var home = root.CreateSubdirectory("home");
        var previous = Environment.GetEnvironmentVariable("HOME");
        var passed = false;
        var profile = TemporaryProfile.Enter();
        try
        {
            Environment.SetEnvironmentVariable("HOME", home.FullName);
            // PowerShell with a profile would run the one of this account. WrappedPromptChecks stands in for it.
            foreach (var shell in (string[])["pwsh", "powershell", "cmd", "git-bash", "cmd+profile", "git-bash+profile"])
            {
                if (!provider.Available().Contains(shell)) Console.WriteLine($"SKIPPED {shell} is not installed");
                else if (shell == "cmd+profile" && IdleShellChecks.HasAutoRun())
                    Console.WriteLine($"SKIPPED {shell}: this account has a Command Prompt AutoRun value");
                else await CheckAsync(shell);
            }
            profile.Leave("Set-PSReadLineOption -HistorySaveStyle SaveNothing");
            passed = true;
        }
        finally
        {
            Environment.SetEnvironmentVariable("HOME", previous);
            if (!passed) Console.WriteLine($"Prompt fixture kept at {root.FullName}");
            else
                for (var attempt = 0; root.Exists; attempt++, root.Refresh())
                    try { root.Delete(recursive: true); }
                    catch (Exception failure) when (attempt < CheckLimits.Hang.TotalSeconds * 10 && failure is IOException or UnauthorizedAccessException)
                    { await Task.Delay(100); }
        }

        async Task CheckAsync(string shell)
        {
            var (kind, userProfile) = KnownShells.Parse(shell);
            var powershell = kind is "pwsh" or "powershell";
            await using var terminal = await provider.StartInFolderAsync(shell, folder.FullName, 240, 20, limit.Token);
            var prompts = await WaitAsync(terminal, read => read.Rows.Length == 1 && read.Folder == folder.FullName);
            // The history of these shells is in the temporary profile. The line is also the first one in Get-History.
            var commands = new List<string>();
            if (powershell) commands.Add("Set-PSReadLineOption -HistorySaveStyle SaveNothing");
            commands.Add($"cd \"{target.Name}\"");
            commands.Add(kind switch
            {
                "cmd" => "for /L %i in (1,1,40) do @echo fill-%i",
                "git-bash" => "for i in {1..40}; do echo fill-$i; done",
                _ => "1..40 | % { \"fill-$_\" }"
            });
            // A failed command keeps its result for the next one.
            commands.AddRange(kind switch
            {
                "cmd" => ["cmd /d /c exit 7", "echo AL-STATUS-%errorlevel%"],
                "git-bash" => ["(exit 7)", "echo AL-STATUS-$?"],
                _ => ["cmd /c exit 7", "\"AL-STATUS-$LASTEXITCODE-$?\"", "Get-Item al-missing", "\"AL-MISSING-$?\"",
                    "\"AL-FIRST-\" + (Get-History)[0].CommandLine"]
            });
            var expected = 1;
            foreach (var command in commands)
            {
                await terminal.WriteAsync(command + "\r", limit.Token);
                expected++;
                prompts = await WaitAsync(terminal, read => read.Rows.Length >= expected);
            }
            var wanted = target.FullName;
            // With its startup files Git Bash shows its own prompt: an empty line, the folder, then the command line.
            var git = shell == "git-bash+profile";
            var visible = powershell ? "PS " + folder.FullName : kind == "cmd" ? folder.FullName : git ? "$" : "bash-";
            string[] lines = [];
            var history = 0;
            // The mark of a prompt arrives before its text.
            prompts = await WaitAsync(terminal, read =>
            {
                var frame = terminal.Snapshot(-1);
                var screen = Enumerable.Range(0, frame.Rows).Select(row =>
                    string.Concat(frame.Runs.Where(run => run.Row == row).Select(run => run.Text)).TrimEnd());
                lines = [.. frame.History, .. screen];
                history = frame.History.Length;
                return read.Folder == wanted && read.History == history &&
                    lines[read.Rows[^1]].StartsWith(visible, StringComparison.Ordinal);
            });

            Check(prompts.History == history && history > 0, $"{shell}: the output scrolled");
            Check(prompts.Rows.Length == expected, $"{shell}: {prompts.Rows.Length} prompts instead of {expected}");
            foreach (var row in prompts.Rows)
                Check(lines[row].StartsWith(visible, StringComparison.Ordinal), $"{shell}: row {row} is '{lines[row]}'");
            var last = lines[prompts.Rows[^1]];
            var same = powershell ? last == $"PS {wanted}>" : kind == "cmd" ? last == wanted + ">"
                : git ? last == "$" && lines[prompts.Rows[^1] - 1].Contains(target.Name, StringComparison.Ordinal)
                : last.StartsWith("bash-", StringComparison.Ordinal) && last.EndsWith('$');
            Check(same, $"{shell}: the visible prompt changed: '{last}'");
            // A close of this shell would not ask.
            for (var until = DateTime.UtcNow + CheckLimits.Hang; terminal.IsIdle != true; await Task.Delay(50, limit.Token))
                Check(DateTime.UtcNow < until, $"{shell}: not idle at its prompt");
            Check(lines.Contains(powershell ? "AL-STATUS-7-False" : "AL-STATUS-7"), $"{shell}: exit status");
            if (powershell)
                Check(lines.Contains("AL-MISSING-False") &&
                    lines.Contains("AL-FIRST-Set-PSReadLineOption -HistorySaveStyle SaveNothing"), $"{shell}: $? and history: " + string.Join(" | ", lines.TakeLast(14)));
            Check(!lines.Any(line => line.Contains("]133", StringComparison.Ordinal) ||
                line.Contains("function global", StringComparison.Ordinal) ||
                line.Contains("PROMPT_COMMAND", StringComparison.Ordinal)), $"{shell}: the integration is visible");
            Console.WriteLine($"PASS real {shell}: {expected} prompt rows, folder after cd, unchanged prompt and status");
        }

        async Task<TerminalPrompts> WaitAsync(ITerminalSession terminal, Func<TerminalPrompts, bool> done)
        {
            var until = DateTime.UtcNow + CheckLimits.Hang;
            while (true)
            {
                var read = terminal.ReadPrompts();
                if (done(read)) return read;
                if (DateTime.UtcNow > until)
                    throw new TimeoutException($"Prompts {string.Join(",", read.Rows)} in '{read.Folder}': " +
                        string.Join(" | ", terminal.Snapshot(-1).Runs.Select(run => run.Text.TrimEnd())));
                await Task.Delay(50, limit.Token);
            }
        }
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
