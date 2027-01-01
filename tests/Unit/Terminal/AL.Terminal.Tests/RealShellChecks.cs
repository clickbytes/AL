using AL.Session.Contracts;
using AL.Terminal;

/// <summary>
/// Starts Git Bash in a temporary home when this computer has it. WSL would run the startup files of the person's own Linux
/// home, so it starts only when AL_TEST_WSL is 1.
/// </summary>
internal static class RealShellChecks
{
    internal static async Task RunAsync()
    {
        using var limit = new CancellationTokenSource(CheckLimits.Hang * 3);
        var provider = new WindowsTerminalProvider();
        var available = provider.Available();
        var root = Directory.CreateTempSubdirectory("al-shell-");
        var folder = root.CreateSubdirectory("work-" + Guid.NewGuid().ToString("N")[..8]);
        var home = root.CreateSubdirectory("home");
        var previous = Environment.GetEnvironmentVariable("HOME");
        var passed = false;
        try
        {
            // Git Bash reads and writes its startup and history files here, never those of the person running the test.
            Environment.SetEnvironmentVariable("HOME", home.FullName);
            File.WriteAllText(Path.Combine(home.FullName, ".bash_profile"), "export AL_USER_FILES=loaded\n");
            if (available.Contains("git-bash"))
            {
                await CheckBashAsync("git-bash", "none");
                await CheckBashAsync("git-bash+profile", "loaded");
            }
            else Console.WriteLine("SKIPPED Git Bash is not installed on this computer");

            if (Environment.GetEnvironmentVariable("AL_TEST_WSL") != "1")
                Console.WriteLine("SKIPPED WSL uses the real Linux home. Set AL_TEST_WSL=1 to test it");
            else if (available.Contains("wsl"))
            {
                await using var wsl = await provider.StartInFolderAsync("wsl", folder.FullName, 240, 30, limit.Token);
                await wsl.WriteAsync("unset HISTFILE; echo AL-$((6*7))-WSL; pwd\r", limit.Token);
                await ExpectAsync(wsl, limit.Token, "AL-42-WSL", "/" + folder.Name);
                Console.WriteLine("PASS real WSL starts the default distribution in the working folder");
            }
            else Console.WriteLine("SKIPPED no WSL distribution is registered for this user");
            passed = true;
        }
        finally
        {
            Environment.SetEnvironmentVariable("HOME", previous);
            if (!passed) Console.WriteLine($"Shell fixture kept at {root.FullName}");
            else Delete(root);
        }

        // One terminal for each program: Git Bash can stop reading keys after a program has ended, also in a console
        // without AL.
        async Task CheckBashAsync(string requested, string userFiles)
        {
            await using (var bash = await StartAsync())
            {
                // ls and uname come from the installation, so they show that the shell finds its own tools.
                await bash.WriteAsync("echo AL-$((6*7))-BASH-${AL_USER_FILES:-none}-$(uname -o); ls -d \"$(pwd -W)\"\r", limit.Token);
                await ExpectAsync(bash, limit.Token, $"AL-42-BASH-{userFiles}-Msys", "/" + folder.Name);
            }
            await using (var bash = await StartAsync())
            {
                // What a program leaves behind goes away with it. The shell itself is two processes, and this program is a third.
                await bash.WriteAsync("bash -c \"printf '\\033[>1u\\033]7501;state=working\\033\\134'; sleep 2; true\"\r", limit.Token);
                while (bash.ReadProgram() is null) await Task.Delay(20, limit.Token);
                if (bash.ReadSignals().Input.Keyboard != 1) throw new InvalidOperationException("The keyboard mode of a running program is gone.");
                while (bash.ReadProgram() is not null) await Task.Delay(50, limit.Token);
                if (bash.ReadSignals().Input.Keyboard != 0) throw new InvalidOperationException("The keyboard mode outlived its program.");
            }
            Console.WriteLine($"PASS real {requested}: marker, own tools, working folder and user files {userFiles}");

            Task<ITerminalSession> StartAsync() => provider.StartInFolderAsync(requested, folder.FullName, 240, 30, limit.Token);
        }
    }

    private static async Task ExpectAsync(ITerminalSession terminal, CancellationToken ct, params string[] markers)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(CheckLimits.Hang);
        string[] lines = [];
        try
        {
            while (!markers.All(marker => lines.Any(line => line.Contains(marker, StringComparison.Ordinal))))
            {
                await Task.Delay(50, limit.Token);
                lines = terminal.Snapshot(-1).Runs.GroupBy(run => run.Row)
                    .Select(row => string.Concat(row.Select(run => run.Text))).ToArray();
            }
        }
        catch (OperationCanceledException)
        {
            throw new TimeoutException($"Shell output did not arrive: {string.Join(" | ", lines)}");
        }
    }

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
}
