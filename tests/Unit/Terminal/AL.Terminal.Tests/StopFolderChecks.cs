using AL.Session.Contracts;
using AL.Terminal;

/// <summary>After the programs of a terminal have stopped, the folder that they ran in can be removed.</summary>
internal static class StopFolderChecks
{
    private const int Rounds = 20;

    internal static async Task RunAsync(CancellationToken ct)
    {
        var provider = new WindowsTerminalProvider();
        var cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        // A command gets no PATH.
        var ping = Path.Combine(Environment.SystemDirectory, "ping.exe");
        for (var round = 1; round <= Rounds; round++)
        {
            var folder = Directory.CreateTempSubdirectory("al-stop-");
            // The child runs in the same folder and outlives its parent for a moment.
            await using var terminal = await provider.StartCommandAsync(cmd, ["/d", "/c", ping, "-n", "60", "127.0.0.1"],
                folder.FullName, 80, 24, ct);
            while (terminal.ReadResources().ActiveProcesses.Value is not >= 2) await Task.Delay(10, ct);
            await terminal.StopProgramsAsync().WaitAsync(ct);
            try { folder.Delete(); }
            catch (IOException failure)
            {
                throw new InvalidOperationException($"Round {round}: the folder is still in use after the stop.", failure);
            }
        }
        Console.WriteLine($"PASS the folder of a stopped terminal is free at once, {Rounds} times");
    }
}
