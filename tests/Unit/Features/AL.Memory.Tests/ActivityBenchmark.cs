using AL.Memory;
using System.Diagnostics;

internal static class ActivityBenchmark
{
    internal static async Task RunAsync(string directory, Guid[] projects)
    {
        var token = CancellationToken.None;
        var end = DateTimeOffset.UtcNow;
        var path = Path.Combine(directory, "benchmark.db");
        await using var store = new ActivityStore(path);
        await store.SetScopeAsync(projects, 90, token);
        var items = Enumerable.Range(0, 100_000).Select(i => new ActivityItem(
            i.ToString(), projects[i % projects.Length], end.AddMinutes(-i - 1), "ci", "Build " + i,
            Detail: i % 101 == 0 ? "Błędy mikrofonu" : "test", Worktree: "feature" + (i % 3))).ToArray();
        var watch = Stopwatch.StartNew();
        await store.AppendAsync(items, token);
        Console.WriteLine($"100,000 rows, 20 projects. Ingest {watch.Elapsed.TotalMilliseconds:N1} ms");
        var query = new ActivityQuery(projects, end.AddHours(-12), end);
        await Measure("12h timeline", query, 720, 100);
        await Measure("12h search", query with { Search = "blad mikrofon" }, 8, 30);
        await Measure("90d timeline", query with { From = end.AddDays(-90) }, 100000, 20);
        await Measure("90d search", query with { From = end.AddDays(-90), Search = "blad mikrofon" }, 991, 3);

        async Task Measure(string name, ActivityQuery range, long expected, int count)
        {
            var results = new List<double>();
            double first = 0;
            for (var i = 0; i <= count; i++)
            {
                watch.Restart();
                var result = await store.QueryAsync(range, token);
                var elapsed = watch.Elapsed.TotalMilliseconds;
                if (result.Summary.Sum(row => row.Count) != expected) throw new Exception("Unexpected benchmark count");
                if (i > 0) results.Add(elapsed);
                else first = elapsed;
            }
            results.Sort();
            Console.WriteLine($"{name} first {first:N2} ms, n={count} repeated p95 {results[(int)Math.Ceiling(count * .95) - 1]:N2} ms");
        }
    }
}
