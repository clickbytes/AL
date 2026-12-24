using System.Diagnostics;
using AL.Session.Client;
using AL.Session.Contracts;

namespace AL.SessionProbe;

internal static class ListingMeasurements
{
    internal static async Task RunAsync(CancellationToken ct)
    {
        var folder = Directory.CreateTempSubdirectory("al-listing-");
        try
        {
            for (int i = 0; i < 2048; ++i)
                File.WriteAllText(Path.Combine(folder.FullName, $"fixture-{i:D4}.txt"), "");
            await using var main = await SessionClient.OpenAsync(ct);
            await using var other = await SessionClient.OpenAsync(ct);
            var shell = await main.CreateInFolderAsync("pwsh", 120, 35, folder.FullName, null, ct);
            var sibling = await other.CreateAsync("cmd", 96, 25, ct);
            try
            {
                await other.WriteAsync(sibling.Id, sibling.Epoch, "@echo off\recho SIBLING-READY\r", ct);
                await UntilAsync(other, sibling, line => line == "SIBLING-READY", -1, ct);
                await main.WriteAsync(shell.Id, shell.Epoch, "Write-Output 'LIST-READY'\r", ct);
                var ready = await UntilAsync(main, shell, line => line == "LIST-READY", -1, ct);
                long start = Stopwatch.GetTimestamp();
                await main.WriteAsync(shell.Id, shell.Epoch, "ls; Write-Output 'LIST-DONE'\r", ct);
                var first = await UntilAsync(main, shell, line => line.Contains("fixture-", StringComparison.Ordinal), ready.Offset, ct);
                Sample("pwsh_ls_first_frame", start);
                var completion = UntilAsync(main, shell, line => line == "LIST-DONE", first.Offset, ct);
                long echoStart = Stopwatch.GetTimestamp();
                await other.WriteAsync(sibling.Id, sibling.Epoch, "echo SIBLING-ACK\r", ct);
                await UntilAsync(other, sibling, line => line == "SIBLING-ACK", -1, ct);
                Sample("sibling_echo_under_listing", echoStart);
                var result = await completion;
                Sample("pwsh_ls_completed_frame", start);
                var historyStart = Stopwatch.GetTimestamp();
                var page = await main.ReadHistoryAsync(shell.Id, shell.Epoch, result.Offset, 0, 40, ct);
                if (page is { Evicted: true })
                {
                    // PowerShell can paint its prompt after the completion marker, invalidating that offset.
                    var latest = await main.ReadAsync(shell.Id, -1, ct);
                    if (latest.Frame is { } frame)
                        page = await main.ReadHistoryAsync(shell.Id, shell.Epoch, frame.Offset, 0, 40, ct);
                }
                if (page is null || page.Rows.Length == 0) throw new InvalidOperationException("listing_history_missing");
                Sample("listing_history_page", historyStart, count: page.Rows.Length);
            }
            finally
            {
                await other.CloseAsync(sibling.Id, sibling.Epoch, ct);
                await main.CloseAsync(shell.Id, shell.Epoch, ct);
            }
            folder.Delete(recursive: true);
        }
        catch { Console.Error.WriteLine($"Retained listing fixture: {folder.FullName}"); throw; }
    }

    private static void Sample(string operation, long start, int count = 1)
    {
        double ms = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        Console.WriteLine(FormattableString.Invariant(
            $"{{\"operation\":\"{operation}\",\"ms\":{ms:F6},\"count\":{count}}}"));
    }

    private static async Task<TerminalFrame> UntilAsync(SessionClient client, SessionInfo job, Func<string, bool> predicate,
        long offset, CancellationToken ct)
    {
        while (true)
        {
            var view = await client.ReadAsync(job.Id, offset, ct);
            if (view.Frame is not { } frame) continue;
            offset = frame.Offset;
            if (frame.Runs.GroupBy(run => run.Row).Any(row =>
                predicate(string.Concat(row.OrderBy(run => run.Column).Select(run => run.Text)).Trim()))) return frame;
        }
    }
}
