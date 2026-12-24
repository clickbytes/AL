using System.Diagnostics;
using AL.Session.Client;
using AL.Session.Contracts;

namespace AL.SessionProbe;

internal static class TerminalMeasurements
{
    internal static async Task RunAsync(SessionClient client, CancellationToken ct)
    {
        // Use generated basenames in a private working directory. No shell text from the caller.
        var root = Directory.CreateTempSubdirectory("al-measure-");
        try
        {
            var job = await client.CreateInFolderAsync("cmd", 96, 25, root.FullName, null, ct);
            try
            {
                await client.WriteAsync(job.Id, job.Epoch, "@echo off\recho MR-READY\r", ct);
                await MarkerAsync(client, job, "MR-READY", ct);
                for (int i = -3; i < 10; i++)
                {
                    var marker = "MR-ECHO-" + i;
                    long start = Stopwatch.GetTimestamp();
                    await client.WriteAsync(job.Id, job.Epoch, $"echo {marker}\r", ct);
                    await MarkerAsync(client, job, marker, ct);
                    if (i >= 0) ControlMeasurements.Sample("echo", start);
                }
                foreach (int mib in new[] { 1, 16 })
                {
                    var file = Path.Combine(root.FullName, "data.txt");
                    var payload = new string('x', 78) + "\r\n";
                    await File.WriteAllTextAsync(file, string.Concat(Enumerable.Repeat(payload, mib * 1048576 / 80)), ct);
                    var marker = "MR-DONE-" + mib;
                    long start = Stopwatch.GetTimestamp();
                    await client.WriteAsync(job.Id, job.Epoch, $"type data.txt && echo {marker}\r", ct);
                    await MarkerAsync(client, job, marker, ct);
                    ControlMeasurements.Sample($"pty_{mib}MiB", start, (int)new FileInfo(file).Length);
                }
            }
            finally { await client.CloseAsync(job.Id, job.Epoch, CancellationToken.None); }
        }
            File.Delete(Path.Combine(root.FullName, "data.txt"));
            root.Delete();
        }
        catch { Console.Error.WriteLine($"Retained measurement fixture: {root.FullName}"); throw; }
    }

    private static async Task MarkerAsync(SessionClient client, SessionInfo job, string expected, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(90));
        long offset = -1;
        while (true)
        {
            var view = await client.FollowAsync(job.Id, offset, limit.Token);
            if (view.Frame is not { } frame) continue;
            offset = frame.Offset;
            if (frame.Runs.GroupBy(r => r.Row).Any(row =>
                string.Concat(row.OrderBy(r => r.Column).Select(r => r.Text)).Trim() == expected)) return;
        }
    }
}
