using System.Diagnostics;

namespace AL.Desktop;

// Prints generated files through the shell and times how long the last line takes to appear on screen.
// Soak repeats the passes until 60 % of its duration is used.
internal static class OutputThroughputPhase
{
    private const string Group = "Output";
    private const double Mebibyte = 1024 * 1024;
    private static readonly TimeSpan FileTimeout = TimeSpan.FromSeconds(30);

    private sealed class Totals
    {
        internal int Lines;
        internal long Bytes;
        internal double Seconds;
        internal int Runs;
    }

    internal static string DataDirectory => Path.Combine(DevMode.Directory, "bench", "data");

    internal static async Task RunAsync(BenchContext context, List<BenchMetric> sink, CancellationToken cancellation)
    {
        var files = new List<BenchDataFile>();
        var totals = new Dictionary<BenchDataKind, Totals>();
        var incomplete = 0;
        try
        {
            var kinds = new List<BenchDataKind> { BenchDataKind.Plain, BenchDataKind.Ansi };
            if (context.Shell == DevShell.PowerShell) kinds.Add(BenchDataKind.Unicode);
            else sink.Add(BenchMetrics.NotAvailable(Group, "Wide Unicode", "cmd prints files in the console code page, not UTF-8"));

            context.Report("Generating test data");
            var marker = BenchData.Marker(context.RunId);
            var bom = context.Shell == DevShell.PowerShell;
            files.AddRange(await Task.Run(() => kinds.Select(kind => BenchData.Generate(DataDirectory,
                $"{context.Tag}-{kind}.txt".ToLowerInvariant(), kind, BenchData.TargetBytes(context.Profile, kind), marker, bom)).ToArray(),
                cancellation));

            var soakBudget = TimeSpan.FromTicks(context.Duration.Ticks * 6 / 10);
            for (var pass = 1; ; pass++)
            {
                foreach (var file in files)
                {
                    cancellation.ThrowIfCancellationRequested();
                    context.Report($"Printing {file.Kind} data (pass {pass})");
                    if (!await PrintAsync(context, file, totals, cancellation)) incomplete++;
                    await Task.Delay(150, cancellation); // the prompt returns after the marker
                }
                if (context.Profile != BenchProfile.Soak || context.Clock.Elapsed >= soakBudget) break;
            }
        }
        finally
        {
            Publish(sink, totals, incomplete);
            DeleteFiles(files);
        }
    }

    private static async Task<bool> PrintAsync(BenchContext context, BenchDataFile file,
        Dictionary<BenchDataKind, Totals> totals, CancellationToken cancellation)
    {
        context.Screen.Expect(frame => ScreenText.Contains(frame, file.Marker));
        var start = Stopwatch.GetTimestamp();
        try
        {
            if (!await context.Terminal.TypeAsync(BenchShellCommands.PrintFile(context.Shell, file.Path))) return false;
            var hit = await context.Screen.WaitAsync(FileTimeout, cancellation);
            if (hit is null)
            {
                await context.Terminal.TypeAsync(BenchShellCommands.Cancel); // stop a print that is too slow
                return false;
            }
            if (!totals.TryGetValue(file.Kind, out var total)) totals[file.Kind] = total = new();
            total.Lines += file.Lines;
            total.Bytes += file.Bytes;
            total.Seconds += Stopwatch.GetElapsedTime(start, hit.Value.Seen).TotalSeconds;
            total.Runs++;
            return true;
        }
        catch (OperationCanceledException)
        {
            await context.Terminal.TypeAsync(BenchShellCommands.Cancel);
            throw;
        }
    }

    private static void Publish(List<BenchMetric> sink, Dictionary<BenchDataKind, Totals> totals, int incomplete)
    {
        foreach (var (kind, total) in totals.OrderBy(entry => entry.Key))
        {
            if (total.Seconds <= 0) continue;
            var label = Label(kind);
            sink.Add(BenchMetrics.Info(Group, label + " lines/s", total.Lines / total.Seconds, "lines/s"));
            sink.Add(BenchMetrics.Info(Group, label + " MiB/s", total.Bytes / Mebibyte / total.Seconds, "MiB/s"));
        }
        if (totals.Count > 0 || incomplete > 0)
            sink.Add(BenchMetrics.Lower(Group, "Prints not finished", incomplete, "count", 0, 0));
    }

    private static string Label(BenchDataKind kind) => kind switch
    {
        BenchDataKind.Ansi => "ANSI colors",
        BenchDataKind.Unicode => "Wide Unicode",
        _ => "Plain text"
    };

    private static void DeleteFiles(IEnumerable<BenchDataFile> files)
    {
        foreach (var file in files)
        {
            try { File.Delete(file.Path); }
            catch (IOException) { /* the shell may still hold the file: leave it, the next run uses another name */ }
            catch (UnauthorizedAccessException) { }
        }
    }
}
