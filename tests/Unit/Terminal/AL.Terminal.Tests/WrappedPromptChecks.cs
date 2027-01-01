using AL.Session.Contracts;
using AL.Terminal;

/// <summary>
/// A prompt that the person made stays, and the marks go around it. The profiles of this account are not read:
/// PowerShell gets the prompt in front of the script that runs after a profile, and Git Bash gets a temporary home.
/// </summary>
internal static class WrappedPromptChecks
{
    // A prompt of two lines that shows what it read, in a shell that asks for strict mode.
    private const string OwnPrompt = "Set-StrictMode -Version Latest; $global:LASTEXITCODE = 0; " +
        "function global:prompt { $q = $?; 'top ' + $q + ' ' + $global:LASTEXITCODE + [char]10 + 'own> ' }; ";
    // A startup file that puts a command with its own PS1 behind the report, as prompt tools for Bash do.
    private const string LateProfile = "PROMPT_COMMAND=\"$PROMPT_COMMAND; PS1=\\\"late \\$? > \\\"\"\n";

    internal static async Task RunAsync()
    {
        using var limit = new CancellationTokenSource(CheckLimits.Hang * 3);
        var provider = new WindowsTerminalProvider();
        var folder = Directory.CreateTempSubdirectory("al-wrapped-");
        var home = folder.CreateSubdirectory("home");
        File.WriteAllText(Path.Combine(home.FullName, ".bash_profile"), LateProfile);
        var previous = Environment.GetEnvironmentVariable("HOME");
        var passed = false;
        var profile = TemporaryProfile.Enter();
        try
        {
            Environment.SetEnvironmentVariable("HOME", home.FullName);
            foreach (var shell in (string[])["pwsh", "powershell"])
                if (provider.Available().Contains(shell)) await PowerShellAsync(shell);
                else Console.WriteLine($"SKIPPED {shell} is not installed");
            if (provider.Available().Contains("git-bash")) await GitBashAsync();
            else Console.WriteLine("SKIPPED Git Bash is not installed");
            // The execution policy here also blocks the line editor, so there is no history to look for.
            profile.Leave(null);
            passed = true;
        }
        finally
        {
            Environment.SetEnvironmentVariable("HOME", previous);
            if (!passed) Console.WriteLine($"Wrapped prompt fixture kept at {folder.FullName}");
            else
                for (var attempt = 0; folder.Exists; attempt++, folder.Refresh())
                    try { folder.Delete(recursive: true); }
                    catch (Exception failure) when (attempt < CheckLimits.Hang.TotalSeconds * 10 && failure is IOException or UnauthorizedAccessException)
                    { await Task.Delay(100); }
        }

        async Task PowerShellAsync(string shell)
        {
            // The policy stands for one that blocks the profile: the script is a command and runs all the same.
            var launch = ShellProcess.PrepareShell(ShellCatalog.BuiltIn.Resolve(shell).Executable,
                "-NoLogo -NoProfile -ExecutionPolicy Restricted -NoExit -Command " +
                $"\"{OwnPrompt}{PowerShellAdapter.PromptScript}\"", folder.FullName);
            await using var terminal = new TerminalSession(120, 30, consume => new WindowsTerminalProcess(launch, 120, 30,
                limit.Token, null, TerminalJobLimits.None, consume), shellProcesses: 1);
            var (prompts, lines) = await RunLinesAsync(terminal, "own>", "cmd /c exit 7", "Get-Date | Out-Null",
                "Get-Item al-missing", "\"AL-STATUS-$LASTEXITCODE-$?\"", "\"AL-FIRST-\" + (Get-History)[0].CommandLine");

            var tops = prompts.Rows.Select(row => lines[row - 1]).ToArray();
            Check(tops.SequenceEqual((string[])
                ["top True 0", "top False 7", "top True 7", "top False 7", "top True 7", "top True 7"]),
                $"{shell}: the prompt of the person did not read the results: {string.Join(" | ", tops)}");
            Check(lines.Contains("AL-STATUS-7-False") && lines.Contains("AL-FIRST-cmd /c exit 7"),
                $"{shell}: $? and history: {string.Join(" | ", lines)}");
            Check(prompts.Folder == folder.FullName && !lines.Any(line => line.Contains("__al_", StringComparison.Ordinal)),
                $"{shell}: folder '{prompts.Folder}' or a visible script");
            Console.WriteLine($"PASS wrapped {shell} prompt: $?, $LASTEXITCODE, folder, strict mode and last line marked");
        }

        async Task GitBashAsync()
        {
            await using var terminal = await provider.StartInFolderAsync("git-bash+profile", folder.FullName, 120, 30,
                limit.Token);
            var (prompts, lines) = await RunLinesAsync(terminal, "late", "(exit 7)", "true");
            var shown = prompts.Rows.Select(row => lines[row]).ToArray();
            // Each row also holds the line that was typed at it.
            Check(shown.Select(line => string.Join(' ', line.Split(' ').Take(3)))
                .SequenceEqual(["late 0 >", "late 7 >", "late 0 >"]),
                $"Git Bash: the later command did not keep the status: {string.Join(" | ", shown)}");
            Check(prompts.Folder == folder.FullName, $"Git Bash: folder '{prompts.Folder}'");
            Console.WriteLine("PASS a Git Bash prompt that a later command sets keeps its marks and the exit status");
        }

        // Types the lines one at a time, each at a marked prompt, and returns the screen when the shell is idle again.
        async Task<(TerminalPrompts Prompts, string[] Lines)> RunLinesAsync(ITerminalSession terminal, string prompt,
            params string[] commands)
        {
            var until = DateTime.UtcNow + CheckLimits.Hang * 2;
            for (var sent = 0; ; sent++)
            {
                while (true)
                {
                    var read = terminal.ReadPrompts();
                    var frame = terminal.Snapshot(-1);
                    string[] lines = [.. frame.History, .. Enumerable.Range(0, frame.Rows).Select(row =>
                        string.Concat(frame.Runs.Where(run => run.Row == row).Select(run => run.Text)).TrimEnd())];
                    if (read.Rows.Length == sent + 1 && lines[read.Rows[^1]].StartsWith(prompt, StringComparison.Ordinal) &&
                        terminal.IsIdle == true)
                    {
                        if (sent == commands.Length) return (read, lines);
                        break;
                    }
                    if (DateTime.UtcNow > until)
                        throw new TimeoutException($"Prompts {string.Join(",", read.Rows)}: {string.Join(" | ", lines)}");
                    await Task.Delay(50, limit.Token);
                }
                await terminal.WriteAsync(commands[sent] + "\r", limit.Token);
            }
        }
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
