using System.Diagnostics;
using System.Text.Json;

namespace AL.PtyProbe;

// The owner keeps the PTY and job. Each short-lived client gets only its own redirected pipes.
internal static class SessionClient
{
    private sealed record Attachment(Guid SessionId, long Generation, int OwnerPid,
        uint RootPid, uint ChildPid, long Counter);

    private sealed record Receipt(int ClientPid, Attachment Observed, char Key);

    private sealed record Visit(Receipt Receipt, bool ForcedExit, int ExitCode,
        long CounterAfterExit, long CounterWhileDetached);

    internal static int Run(string[] args)
    {
        if (args is not [string key] || key.Length != 1 || key[0] is < 'a' or > 'f')
            return 2;

        var message = Console.ReadLine();
        if (message is null)
            return 3;
        var observed = JsonSerializer.Deserialize<Attachment>(message);
        if (observed is null || observed.SessionId == Guid.Empty || observed.Generation < 1)
            return 4;

        Console.WriteLine(JsonSerializer.Serialize(new Receipt(Environment.ProcessId, observed, key[0])));
        // The owner acknowledges only after the PTY descendant responds.
        return Console.ReadLine() == "ack" ? 0 : 5;
    }

    internal static object Exercise(uint rootPid, uint childPid, Func<long> counter,
        Func<char, bool> sendAndCheck, Action? afterClientCrash = null)
    {
        var session = new Attachment(Guid.NewGuid(), 1, Environment.ProcessId, rootPid, childPid, counter());
        var visits = new List<Visit>();
        foreach (char key in "abc")
        {
            var snapshot = session with { Counter = counter() };
            if (visits.Count != 0 && snapshot.Counter < visits[^1].CounterWhileDetached)
                throw new InvalidDataException("Progress lost between clients");

            bool forceExit = key == 'b';
            var (receipt, exitCode) = Connect(snapshot, key, forceExit, sendAndCheck);
            long detached = counter();
            if (forceExit) afterClientCrash?.Invoke();
            if (!SpinWait.SpinUntil(() => counter() > detached, TimeSpan.FromSeconds(4)))
                throw new TimeoutException("No progress while the client was absent");
            visits.Add(new Visit(receipt, forceExit, exitCode, detached, counter()));
        }
        return visits;
    }

    private static (Receipt, int) Connect(Attachment snapshot, char key, bool forceExit,
        Func<char, bool> sendAndCheck)
    {
        var start = new ProcessStartInfo(Environment.ProcessPath!)
        {
            ArgumentList = { "--client", key.ToString() },
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            CreateNoWindow = true
        };
        using var client = Process.Start(start) ?? throw new IOException("Unable to start client");
        try
        {
            client.StandardInput.WriteLine(JsonSerializer.Serialize(snapshot));
            string line = client.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5))
                .GetAwaiter().GetResult() ?? throw new EndOfStreamException("Client exited before attach");
            var receipt = JsonSerializer.Deserialize<Receipt>(line);
            if (receipt is null || receipt.ClientPid != client.Id ||
                receipt.Observed != snapshot || receipt.Key != key)
                throw new InvalidDataException("Stale attachment or wrong input");
            if (!sendAndCheck(receipt.Key))
                throw new InvalidDataException("Missing terminal response to client input");

            if (forceExit)
                client.Kill();
            else
                client.StandardInput.WriteLine("ack");
            if (!client.WaitForExit(5000))
                throw new TimeoutException("Client did not exit");
            if (forceExit ? client.ExitCode == 0 : client.ExitCode != 0)
                throw new InvalidDataException($"Unexpected client exit code {client.ExitCode}");
            return (receipt, client.ExitCode);
        }
        finally
        {
            if (!client.HasExited)
            {
                client.Kill();
                if (!client.WaitForExit(5000))
                    throw new TimeoutException("Client cleanup failed");
            }
        }
    }
}
