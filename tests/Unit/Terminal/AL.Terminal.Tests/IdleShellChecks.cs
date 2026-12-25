using AL.Session.Contracts;
using AL.Terminal;

/// <summary>
/// A terminal is idle only when AL started a shell it knows and that shell runs no program. AL ends an idle terminal
/// without a question, so every other case has to answer with "no" or with "cannot tell".
/// </summary>
internal static class IdleShellChecks
{
    internal static async Task RunAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var ct = limit.Token;
        var provider = new WindowsTerminalProvider();
        var available = provider.Available();
        var folder = Directory.CreateTempSubdirectory("al-idle-");
        var home = folder.CreateSubdirectory("home");
        var previous = Environment.GetEnvironmentVariable("HOME");
        var passed = false;
        try
        {
            Environment.SetEnvironmentVariable("HOME", home.FullName);
            await CheckShellAsync("cmd", "ping -n 6 127.0.0.1\r");
            if (available.Contains("powershell")) await CheckShellAsync("powershell", "ping.exe -n 6 127.0.0.1\r");
            if (available.Contains("git-bash")) await CheckShellAsync("git-bash", "ping -n 6 127.0.0.1\r");
            else Console.WriteLine("SKIPPED Git Bash is not installed on this computer");

            var cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
            await using (var custom = await provider.StartCustomShellAsync(cmd, [], folder.FullName, 120, 30, ct))
                Check(custom.IsIdle is null, "a custom shell cannot be told to be idle");
            await using (var command = await provider.StartCommandAsync(cmd, [], folder.FullName, 120, 30, ct))
                Check(command.IsIdle is null, "a command line tool cannot be told to be idle");
            passed = true;
            Console.WriteLine("PASS idle shells, running programs and terminals that cannot tell");
        }
        finally
        {
            Environment.SetEnvironmentVariable("HOME", previous);
            if (!passed) Console.WriteLine($"Idle fixture kept at {folder.FullName}");
            else Delete(folder);
        }

        async Task CheckShellAsync(string shell, string program)
        {
            var terminal = await provider.StartInFolderAsync(shell, folder.FullName, 120, 30, ct);
            await using (terminal)
            {
                await UntilAsync(terminal, true, $"{shell} at its prompt is idle", ct);
                await terminal.WriteAsync(program, ct);
                await UntilAsync(terminal, false, $"{shell} with a running program is busy", ct);
                await UntilAsync(terminal, true, $"{shell} is idle again after its program", ct);
            }
            Check(terminal.IsIdle is null, $"an ended {shell} cannot tell");
        }
    }

    private static async Task UntilAsync(ITerminalSession terminal, bool idle, string label, CancellationToken ct)
    {
        while (terminal.IsIdle != idle)
        {
            if (ct.IsCancellationRequested) throw new TimeoutException(label);
            await Task.Delay(20, CancellationToken.None);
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

    private static void Check(bool success, string label)
    {
        if (!success) throw new InvalidOperationException(label);
    }
}
