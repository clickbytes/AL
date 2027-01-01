using AL.Session.Contracts;
using AL.Terminal;
using Microsoft.Win32;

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
    // Only for a shell that hangs: on a busy computer PowerShell can need a second for each typed character.
    private static TimeSpan Hung => CheckLimits.Hang * 2;
    // Longer than a prompt has to stay before it counts, also after a line that was typed ahead.
    private static readonly TimeSpan InterruptPause = TimeSpan.FromSeconds(10);

    internal static async Task RunAsync()
    {
        // Only ends a check that hangs. Every shell here is real, and Git Bash takes long to start on a busy computer.
        using var limit = new CancellationTokenSource(CheckLimits.Hang * 7);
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

            // With the startup files of the person the shell marks its prompts too. An AutoRun value can replace the
            // prompt of cmd, which AL then cannot know.
            if (HasAutoRun()) Console.WriteLine("SKIPPED cmd+profile: this account has a Command Prompt AutoRun value");
            else await WithProfileAsync("cmd+profile");
            if (available.Contains("git-bash")) await WithProfileAsync("git-bash+profile");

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
                await BusyAsync(terminal, "ping -t 127.0.0.1\r", "Reply from", "cmd with ping");
                await InterruptedAsync(terminal, "cmd after ping");
                await BusyAsync(terminal, "pause\r", "Press any key", "cmd at pause");
                await terminal.WriteAsync("\r", ct);
                await IdleAsync(terminal, "cmd after pause");
                await BusyAsync(terminal, "set /p answer=Value: \r", "Value:", "cmd at set /p");
                await terminal.WriteAsync("x\r", ct);
                await IdleAsync(terminal, "cmd after set /p");
                // Without the output of the pause above, which could scroll away or be taken for the next one.
                await terminal.WriteAsync("cls\r", ct);
                await IdleAsync(terminal, "cmd after cls");
                // Typed ahead: the next line runs inside the shell as soon as the program ends.
                await terminal.WriteAsync("ping -n 3 127.0.0.1\r", ct);
                await terminal.WriteAsync("pause\r", ct);
                // The interrupt has to reach the pause: during ping it would leave that pause running.
                await NeverUntilAsync(terminal, () => Shown(terminal, "Press any key") == 1, "cmd with a line typed ahead");
                await NeverAsync(terminal, "cmd at the pause typed ahead");
                await InterruptedAsync(terminal, "cmd after the line typed ahead");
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
                // Short lines: PowerShell draws the line again for each character, which is slow on a busy computer.
                await BusyAsync(terminal, "write-host x$(1);sleep 30\r", "x1", $"{shell} with Start-Sleep");
                await InterruptedAsync(terminal, $"{shell} after Start-Sleep");
                await BusyAsync(terminal, "write-host x$(2);for(){sleep -m 50}\r", "x2", $"{shell} with a silent loop");
                await InterruptedAsync(terminal, $"{shell} after a loop");
                await BusyAsync(terminal, "ping.exe -t 127.0.0.1\r", "Reply from", $"{shell} with ping");
                await InterruptedAsync(terminal, $"{shell} after ping");
                await BusyAsync(terminal, "if ($true) {\r", ">>", $"{shell} at a continuation prompt");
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
            await using (var terminal = await StartAsync("git-bash"))
            {
                await IdleAsync(terminal, "a fresh Git Bash prompt");
                await TypedAsync(terminal, "ls");
            }
            // One terminal for each: Git Bash can stop reading keys after an interrupted program, also in a console
            // without AL.
            foreach (var (line, output, label) in new[]
            {
                ("echo sta''rted; while sleep 1; do :; done\r", "started", "a sleeping loop"),
                ("echo sta''rted; while :; do :; done\r", "started", "a builtin loop"),
                ("echo sta''rted; read answer\r", "started", "read"),
                ("ping -t 127.0.0.1\r", "Reply from", "ping")
            })
            {
                await using var terminal = await StartAsync("git-bash");
                await IdleAsync(terminal, $"a fresh Git Bash prompt before {label}");
                await BusyAsync(terminal, line, output, $"bash with {label}");
                await InterruptedAsync(terminal, $"bash after {label}");
            }
            Console.WriteLine("PASS idle Git Bash: fresh and unsent; loops, read and ping are not");
        }

        async Task WithProfileAsync(string shell)
        {
            await using var terminal = await StartAsync(shell);
            await IdleAsync(terminal, $"a fresh {shell} prompt");
            await TypedAsync(terminal, "echo not sent");
            Console.WriteLine($"PASS idle {shell}: fresh and unsent with its startup files");
        }

        async Task IdleAsync(ITerminalSession terminal, string label)
        {
            var until = DateTime.UtcNow + Hung;
            while (terminal.IsIdle != true)
            {
                if (DateTime.UtcNow > until)
                    throw new TimeoutException($"Not idle: {label}. {Screen(terminal)}");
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
            var until = DateTime.UtcNow + Hung;
            while (!done())
            {
                Require(terminal.IsIdle != true, $"Idle, but must not be: {label}");
                if (DateTime.UtcNow > until) throw new TimeoutException($"Nothing came of {label}. {Screen(terminal)}");
                await Task.Delay(20, ct);
            }
        }

        static string Screen(ITerminalSession terminal) => string.Join(" | ",
            terminal.Snapshot(-1).Runs.Select(run => run.Text.TrimEnd()).Where(text => text.Length > 0));

        static int Shown(ITerminalSession terminal, string start) => terminal.Snapshot(-1).Runs
            .Count(run => run.Text.StartsWith(start, StringComparison.Ordinal));

        // On a busy computer a program can start many seconds later. An interrupt that comes before it is lost.
        async Task BusyAsync(ITerminalSession terminal, string line, string output, string label)
        {
            var before = Shown(terminal, output);
            await terminal.WriteAsync(line, ct);
            await NeverUntilAsync(terminal, () => Shown(terminal, output) > before, label);
            await NeverAsync(terminal, label);
        }

        async Task InterruptedAsync(ITerminalSession terminal, string label)
        {
            // Git Bash loses an interrupt that comes between two programs of a loop, so it is sent again, as a person does.
            var until = DateTime.UtcNow + Hung;
            while (terminal.IsIdle != true)
            {
                if (DateTime.UtcNow > until)
                    throw new TimeoutException($"Not idle: {label}. {Screen(terminal)}");
                await terminal.WriteAsync(Interrupt, ct);
                var again = DateTime.UtcNow + InterruptPause;
                while (terminal.IsIdle != true && DateTime.UtcNow < again) await Task.Delay(20, ct);
            }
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

    /// <summary>A Command Prompt that runs its startup command can get another prompt from it.</summary>
    internal static bool HasAutoRun() => new[] { Registry.CurrentUser, Registry.LocalMachine }.Any(hive =>
    {
        using var key = hive.OpenSubKey(@"Software\Microsoft\Command Processor");
        return key?.GetValue("AutoRun") is string { Length: > 0 };
    });

    // A closed job can release the working directory a moment later.
    private static void Delete(DirectoryInfo directory)
    {
        for (var attempt = 0; ; attempt++)
        {
            try { directory.Delete(recursive: true); return; }
            catch (Exception failure) when (attempt < CheckLimits.Hang.TotalSeconds * 10 && failure is IOException or UnauthorizedAccessException)
            { Thread.Sleep(100); }
        }
    }

    private static void Require(bool condition, string label)
    {
        if (!condition) throw new InvalidOperationException(label);
    }
}
