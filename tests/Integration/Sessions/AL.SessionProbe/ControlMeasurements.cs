using System.Diagnostics;
using AL.Session.Client;
using AL.Session.Contracts;

namespace AL.SessionProbe;

internal static class ControlMeasurements
{
    internal static async Task HoldAsync(CancellationToken ct)
    {
        var signal = Environment.GetEnvironmentVariable("AL_MEASURE_SIGNAL");
        if (signal is null || !Path.IsPathFullyQualified(signal) || File.Exists(signal))
            throw new InvalidOperationException("invalid_signal");
        await using var client = await SessionClient.OpenAsync(ct);
        var created = new List<SessionInfo>();
        try
        {
            for (int i = 0; i < 7; i++) created.Add(await client.CreateAsync("cmd", 96, 25, ct));
            if ((await client.ReadDomainsAsync(ct)).RootReservedSlots != 8)
                throw new InvalidOperationException("expected_eight");
            using (File.Open(signal + ".ready", FileMode.CreateNew, FileAccess.Write)) { }
            while (!File.Exists(signal)) await Task.Delay(100, ct);
        }
        finally { await CloseAsync(client, created); }
    }

    private static async Task CloseAsync(SessionClient client, IEnumerable<SessionInfo> sessions)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await Task.WhenAll(sessions.Select(s => client.CloseAsync(s.Id, s.Epoch, limit.Token)));
    }

    internal static void Sample(string operation, long start, int bytes = 0, int count = 1)
    {
        double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        Console.WriteLine(FormattableString.Invariant(
            $"{{\"operation\":\"{operation}\",\"ms\":{ms:F6},\"bytes\":{bytes},\"count\":{count}}}"));
    }

    internal static async Task RunAsync(CancellationToken ct)
    {
        await using var a = await SessionClient.OpenAsync(ct);
        await using var b = await SessionClient.OpenAsync(ct);
        if ((await a.ListAsync(ct)).Length != 0 || a.Generation != b.Generation)
            throw new InvalidOperationException("private_owner_required");
        try
        {
            for (int i = -3; i < 30; i++) await CycleAsync(a, b, i >= 0, ct);
            await ResourcesAsync(a, ct);
            await LoadAsync(a, b, ct);
            await TerminalMeasurements.RunAsync(a, ct);
        }
        finally
        {
            foreach (var client in new[] { a, b })
                await CloseAsync(client, (await client.ListAsync(CancellationToken.None)).Where(s => s.CanWrite));
        }
        if ((await a.ReadDomainsAsync(ct)).RootReservedSlots != 0)
            throw new InvalidOperationException("reservation_leak");
    }

    private static async Task CycleAsync(SessionClient a, SessionClient b, bool report, CancellationToken ct)
    {
        long start = Stopwatch.GetTimestamp();
        var job = await a.CreateAsync("cmd", 96, 25, ct);
        if (report) Sample("create", start);
        using var shell = Process.GetProcessById(job.ProcessId);
        _ = shell.Handle;
        start = Stopwatch.GetTimestamp();
        var observer = await b.AttachAsync(job.Id, ct);
        if (report) Sample("attach", start);
        start = Stopwatch.GetTimestamp();
        var owner = await b.TakeAsync(job.Id, observer.Epoch, ct);
        if (report) Sample("take", start);
        start = Stopwatch.GetTimestamp();
        await b.DetachAsync(job.Id, ct);
        if (report) Sample("detach", start);
        var vacant = await a.AttachAsync(job.Id, ct);
        start = Stopwatch.GetTimestamp();
        var claimed = await a.ClaimAsync(job.Id, vacant.Epoch, ct);
        if (report) Sample("claim", start);
        if (observer.CanWrite || !owner.CanWrite || !claimed.CanWrite || claimed.Epoch <= owner.Epoch)
            throw new InvalidOperationException("wrong_lease");
        start = Stopwatch.GetTimestamp();
        await a.CloseAsync(job.Id, claimed.Epoch, ct);
        if (report) Sample("close", start);
        await shell.WaitForExitAsync(ct);
        if ((await a.ReadDomainsAsync(ct)).RootReservedSlots != 0)
            throw new InvalidOperationException("late_release");
        if (report) Sample("close_and_release", start);
    }

    private static async Task ResourcesAsync(SessionClient client, CancellationToken ct)
    {
        var job = await client.CreateAsync("cmd", 96, 25, ct);
        for (int i = -3; i < 100; i++)
        {
            long start = Stopwatch.GetTimestamp();
            _ = await client.ReadResourcesAsync(job.Id, ct);
            if (i >= 0) Sample("resources", start);
            if (i >= 30) continue;
            int value = i % 2 == 0 ? 400 : 500;
            start = Stopwatch.GetTimestamp();
            var updated = await client.SetCpuLimitAsync(job.Id, job.Epoch, value, ct);
            if (i >= 0) Sample("resources.cpu", start);
            if (updated.RequestedCpuBasisPoints.Value != value ||
                (await client.ReadResourcesAsync(job.Id, ct)).LocalCpuBasisPoints.Value != value)
                throw new InvalidOperationException("job_limit");
        }
        await client.CloseAsync(job.Id, job.Epoch, ct);
    }

    private static async Task LoadAsync(SessionClient writer, SessionClient viewer, CancellationToken ct)
    {
        var jobs = new List<SessionInfo>();
        foreach (var size in new[] { 1, 4, 8 })
        {
            while (jobs.Count < size) jobs.Add(await writer.CreateAsync("cmd", 96, 25, ct));
            long start = Stopwatch.GetTimestamp();
            for (int i = 0; i < 25; i++)
            {
                var results = await Task.WhenAll(writer.ListAsync(ct), viewer.ListAsync(ct));
                if (results.Any(r => r.Length != size)) throw new InvalidOperationException("list_mismatch");
            }
            Sample($"list_{size}", start, count: 50);
        }
        await CloseAsync(writer, jobs);
    }
}
