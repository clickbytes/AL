using AL.Session.Contracts;
using AL.Terminal;

/// <summary>
/// A terminal is idle only when AL started a shell it knows, that shell runs no program and it waits at its prompt.
/// AL ends an idle terminal without a question, so every other case has to answer with "no" or with "cannot tell".
/// </summary>
internal static class IdleShellChecks
{
    private const string Interrupt = "\u0003";
    private const string NoHistory = "Set-PSReadLineOption -HistorySaveStyle SaveNothing";
    // Longer than a prompt takes to count as drawn.
    private static readonly TimeSpan Watched = TimeSpan.FromSeconds(2);

    internal static async Task RunAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(240));
        var ct = limit.Token;
        var provider = new WindowsTerminalProvider();
        var available = provider.Available();
        var folder = Directory.CreateTempSubdirectory("al-idle-");
        var home = folder.CreateSubdirectory("home");
        File.WriteAllText(Path.Combine(home.FullName, ".bash_profile"), "PS1='own> '\n");
        var previous = Environment.GetEnvironmentVariable("HOME");
        var passed = false;
        var profile = TemporaryProfile.Enter();
        try
        {
            Environment.SetEnvironmentVariable("HOME", home.FullName);
            await CmdAsync();
            foreach (var shell in (string[])["pwsh", "powershell"])
                if (available.Contains(shell)) await PowerShellAsync(shell);
                else Console.WriteLine($"SKIPPED {shell} is not installed on this computer");
            if (available.Contains("git-bash")) await GitBashAsync();
            else Console.WriteLine("SKIPPED Git Bash is not installed on this computer");

            // Startup files of the person: no marks are added, so AL cannot tell.
            await UnmarkedAsync("cmd+profile", ">");
            if (available.Contains("git-bash")) await UnmarkedAsync("git-bash+profile", "own>");

            Baselines();
            var cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
            await using (var custom = await provider.StartCustomShellAsync(cmd, [], folder.FullName, 120, 30, ct))
                await NoShellAsync((TerminalSession)custom, "a custom shell");
            await using (var command = await provider.StartCommandAsync(cmd, [], folder.FullName, 120, 30, ct))
                await NoShellAsync((TerminalSession)command, "a command line tool");
            // The start paths of agents and SSH, with cmd in the place of their programs.
            var context = new TerminalLaunchContext(new Dictionary<string, string>
                { ["SystemRoot"] = Environment.GetEnvironmentVariable("SystemRoot")! }, TerminalJobLimits.Agent);
            await using (var agent = await TerminalSession.StartAgentAsync(cmd, ["/d"], folder.FullName, context, 120, 30, ct))
                await NoShellAsync(agent, "an agent");
            await using (var ssh = await TerminalSession.StartSshAsync(cmd, ["/d"], folder.FullName, 120, 30, ct))
                await NoShellAsync(ssh, "an SSH terminal");
            profile.Leave(NoHistory);
            passed = true;
            Console.WriteLine("PASS idle only at a marked prompt without a child process");
        }
        finally
        {
            Environment.SetEnvironmentVariable("HOME", previous);
            if (!passed) Console.WriteLine($"Idle fixture kept at {folder.FullName}");
            else Delete(folder);
        }

        // AL sees the end of a program only in shells whose programs run in the job of the terminal.
        static void Baselines()
        {
            var expected = new Dictionary<string, int>
                { ["pwsh"] = 1, ["powershell"] = 1, ["cmd"] = 1, ["git-bash"] = 2, ["wsl"] = 0 };
            foreach (var shell in KnownShells.BuiltIn)
                foreach (var requested in (string[])[shell.Id, KnownShells.WithProfile(shell.Id)])
                    Require(expected.TryGetValue(shell.Id, out var processes) &&
                        TerminalSession.IdleProcesses(requested) == processes, $"the processes of an idle {requested}");
        }

        async Task NoShellAsync(TerminalSession terminal, string label)
        {
            Require(terminal.ShellProcesses == 0, $"{label} has no idle shell");
            await NeverAsync(terminal, label);
        }

        async Task<ITerminalSession> StartAsync(string shell) =>
            await provider.StartInFolderAsync(shell, folder.FullName, 120, 30, ct);

        async Task CmdAsync()
        {
            var terminal = await StartAsync("cmd");
            await using (terminal)
            {
                await IdleAsync(terminal, "a fresh cmd prompt");
                await TypedAsync(terminal, "echo not sent");
                await BusyAsync(terminal, "ping -t 127.0.0.1\r", "cmd with ping");
                await InterruptedAsync(terminal, "cmd after ping");
                await BusyAsync(terminal, "pause\r", "cmd at pause");
                await terminal.WriteAsync("\r", ct);
                await IdleAsync(terminal, "cmd after pause");
                await BusyAsync(terminal, "set /p answer=Value: \r", "cmd at set /p");
                await terminal.WriteAsync("x\r", ct);
                await IdleAsync(terminal, "cmd after set /p");
                // Typed ahead: the next line runs inside the shell as soon as the program ends.
                await terminal.WriteAsync("ping -n 3 127.0.0.1\r", ct);
                await terminal.WriteAsync("pause\r", ct);
                // The interrupt has to reach the second pause: during ping it would leave that pause running.
                await NeverUntilAsync(terminal, () => Pauses(terminal) == 2, "cmd with a line typed ahead");
                await NeverAsync(terminal, "cmd at the pause typed ahead");
                await InterruptedAsync(terminal, "cmd after the line typed ahead");
                await terminal.WriteAsync("cls\r", ct);
                await IdleAsync(terminal, "cmd after cls");
            }
            Require(terminal.IsIdle is null, "an ended cmd cannot tell");
            Console.WriteLine("PASS idle cmd: fresh, typed and not sent; ping, pause, set /p and typed ahead are not");
        }

        async Task PowerShellAsync(string shell)
        {
            var terminal = await StartAsync(shell);
            await using (terminal)
            {
                await IdleAsync(terminal, $"a fresh {shell} prompt");
                await terminal.WriteAsync(NoHistory + "\r", ct);
                await IdleAsync(terminal, $"{shell} after a command");
                await TypedAsync(terminal, "Get-Date");
                await BusyAsync(terminal, "Start-Sleep 30\r", $"{shell} with Start-Sleep");
                await InterruptedAsync(terminal, $"{shell} after Start-Sleep");
                await BusyAsync(terminal, "while ($true) { [Threading.Thread]::Sleep(50) }\r", $"{shell} with a silent loop");
                await InterruptedAsync(terminal, $"{shell} after a loop");
                await BusyAsync(terminal, "ping.exe -t 127.0.0.1\r", $"{shell} with ping");
                await InterruptedAsync(terminal, $"{shell} after ping");
                await BusyAsync(terminal, "if ($true) {\r", $"{shell} at a continuation prompt");
                await InterruptedAsync(terminal, $"{shell} after a continuation prompt");
                await terminal.WriteAsync("cls\r", ct);
                await IdleAsync(terminal, $"{shell} after cls");
                await terminal.WriteAsync("function global:prompt { 'own> ' }\r", ct);
                await NeverAsync(terminal, $"{shell} with a prompt without marks");
            }
            Console.WriteLine($"PASS idle {shell}: fresh and unsent; Start-Sleep, loops, ping, >> and own prompt are not");
        }

        async Task GitBashAsync()
        {
            var terminal = await StartAsync("git-bash");
            await using (terminal)
            {
                await IdleAsync(terminal, "a fresh Git Bash prompt");
                await TypedAsync(terminal, "ls");
                await BusyAsync(terminal, "while sleep 1; do :; done\r", "bash with a sleeping loop");
                await InterruptedAsync(terminal, "bash after a loop");
                await BusyAsync(terminal, "while :; do :; done\r", "bash with a builtin loop");
                await InterruptedAsync(terminal, "bash after a builtin loop");
                await BusyAsync(terminal, "read answer\r", "bash at read");
                await InterruptedAsync(terminal, "bash after read");
                await BusyAsync(terminal, "ping -t 127.0.0.1\r", "bash with ping");
                await InterruptedAsync(terminal, "bash after ping");
            }
            Console.WriteLine("PASS idle Git Bash: fresh and unsent; loops, read and ping are not");
        }

        async Task UnmarkedAsync(string shell, string prompt)
        {
            await using var terminal = await StartAsync(shell);
            while (!terminal.Snapshot(-1).Runs.Any(run => run.Text.Contains(prompt, StringComparison.Ordinal)))
                await Task.Delay(50, ct);
            await NeverAsync(terminal, $"{shell}, which marks no prompts");
            Console.WriteLine($"PASS unknown {shell}: a prompt without marks");
        }

        async Task IdleAsync(ITerminalSession terminal, string label)
        {
            var until = DateTime.UtcNow.AddSeconds(30);
            while (terminal.IsIdle != true)
            {
                if (DateTime.UtcNow > until)
                    throw new TimeoutException($"Not idle: {label}. " + string.Join(" | ",
                        terminal.Snapshot(-1).Runs.Select(run => run.Text.TrimEnd()).Where(text => text.Length > 0)));
                await Task.Delay(20, ct);
            }
        }

        async Task NeverAsync(ITerminalSession terminal, string label, TimeSpan? time = null)
        {
            var until = DateTime.UtcNow + (time ?? Watched);
            while (DateTime.UtcNow < until)
            {
                Require(terminal.IsIdle != true, $"Idle, but must not be: {label}");
                await Task.Delay(20, ct);
            }
        }

        async Task NeverUntilAsync(ITerminalSession terminal, Func<bool> done, string label)
        {
            var until = DateTime.UtcNow.AddSeconds(30);
            while (!done())
            {
                Require(terminal.IsIdle != true, $"Idle, but must not be: {label}");
                if (DateTime.UtcNow > until) throw new TimeoutException($"Nothing came of {label}.");
                await Task.Delay(20, ct);
            }
        }

        static int Pauses(ITerminalSession terminal) => terminal.Snapshot(-1).Runs
            .Count(run => run.Text.StartsWith("Press any key", StringComparison.Ordinal));

        async Task BusyAsync(ITerminalSession terminal, string line, string label)
        {
            await terminal.WriteAsync(line, ct);
            await NeverAsync(terminal, label);
        }

        async Task InterruptedAsync(ITerminalSession terminal, string label)
        {
            await terminal.WriteAsync(Interrupt, ct);
            await IdleAsync(terminal, label);
        }

        // Text that is not sent is lost on close, as in any terminal.
        async Task TypedAsync(ITerminalSession terminal, string text)
        {
            await terminal.WriteAsync(text, ct);
            await Task.Delay(Watched, ct);
            await IdleAsync(terminal, $"'{text}' typed and not sent");
            await terminal.WriteAsync(Interrupt, ct);
            // The terminal was idle before. The shell drops input that arrives while it still handles Ctrl+C.
            await Task.Delay(Watched, ct);
            await IdleAsync(terminal, $"after '{text}' was dropped");
        }
    }

    // A closed job can release the working directory a moment later.
    private static void Delete(DirectoryInfo directory)
    {
        for (var attempt = 0; ; attempt++)
        {
            try { directory.Delete(recursive: true); return; }
            catch (Exception failure) when (attempt < 50 && failure is IOException or UnauthorizedAccessException)
            { Thread.Sleep(100); }
        }
    }

    private static void Require(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException(label);
    }
}
