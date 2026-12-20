using AL.Session.Client;
using AL.Session.Contracts;

internal static class IdleMatrix
{
    internal static async Task RunAsync()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(110));
        var ct = timeout.Token;
        await using var client = await SessionClient.OpenAsync(ct);
        SessionInfo[] initial;
        while ((initial = await client.ListAsync(ct)).Length == 0) await Task.Delay(100, ct);
        var gui = initial.Single();
        if (gui.Exited || gui.Shell != "cmd") throw new InvalidOperationException("Expected one GUI CMD.");
        var created = new List<SessionInfo>();
        await client.AttachAsync(gui.Id, ct);
        try
        {
            foreach (var count in new[] { 1, 4, 8 })
            {
                while (created.Count + 1 < count) created.Add(await client.CreateAsync("cmd", 96, 25, ct));
                var sessions = await client.ListAsync(ct);
                var expected = created.Append(gui).ToArray();
                if (!sessions.Select(s => s.Id).ToHashSet().SetEquals(expected.Select(s => s.Id)))
                    throw new InvalidOperationException("Unexpected lab membership.");
                foreach (var item in expected)
                {
                    var reading = await client.ReadResourcesAsync(item.Id, ct);
                    if (reading.LocalCpuBasisPoints.Value != 500 || reading.ActiveProcesses.Value != 1)
                        throw new InvalidOperationException("Unexpected job cap or process count.");
                }
                Console.WriteLine($"READY {count} {client.OwnerProcessId} {client.Generation} {string.Join(",", expected.Select(s => s.ProcessId))}");
                Console.Out.Flush();
                if (await Console.In.ReadLineAsync(ct) != "next") throw new InvalidOperationException("Sampler stopped.");
            }
        }
        finally
        {
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            foreach (var job in created) await client.CloseAsync(job.Id, job.Epoch, cleanup.Token);
            await client.DetachAsync(gui.Id, cleanup.Token);
        }
    }
}
