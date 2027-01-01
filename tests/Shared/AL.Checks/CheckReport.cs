using System.Diagnostics;
using System.Globalization;

namespace AL.Checks;

/// <summary>
/// What a run says: one line per check, and at the end the failures with their stacks, the slowest checks and the
/// result. No line begins with PASS or SKIP, which belong to the checks.
/// </summary>
internal sealed class CheckReport(TextWriter output)
{
    private readonly List<(string Name, TimeSpan Time)> times = [];
    private readonly List<(string Title, Exception Failure)> failures = [];
    private readonly Stopwatch total = Stopwatch.StartNew();
    private int failed;

    internal void Passed(string name, TimeSpan time)
    {
        times.Add((name, time));
        output.WriteLine($"ok     {Seconds(time)}  {name}");
    }

    internal void Failed(string name, TimeSpan time, Exception failure, string? after)
    {
        var title = after is null ? name : $"{name} (after a failure of {after})";
        times.Add((name, time));
        failed++;
        failures.Add((title, failure));
        output.WriteLine($"FAILED {Seconds(time)}  {title}: {failure.Message}");
    }

    /// <summary>A failure that is not one of a check, such as a reset that did not work.</summary>
    internal void Broken(string what, Exception failure)
    {
        failures.Add((what, failure));
        output.WriteLine($"FAILED {what}: {failure.Message}");
    }

    internal void Hung(string name, TimeSpan limit)
    {
        times.Add((name, limit));
        failed++;
        failures.Add((name, new TimeoutException($"No end after {limit.TotalSeconds:0.#} s. The run stops here.")));
        End();
    }

    internal int End()
    {
        foreach (var (title, failure) in failures)
        {
            output.WriteLine();
            output.WriteLine($"FAILED {title}");
            output.WriteLine(failure);
        }
        if (times.Count > 1)
        {
            output.WriteLine();
            output.WriteLine("Slowest:");
            foreach (var (name, time) in times.OrderByDescending(check => check.Time).Take(5))
                output.WriteLine($"       {Seconds(time)}  {name}");
        }
        var checks = times.Count == 1 ? "1 check" : $"{times.Count} checks";
        var took = string.Create(CultureInfo.InvariantCulture, $"{total.Elapsed.TotalSeconds:0.0} s");
        output.WriteLine();
        output.WriteLine(failures.Count == 0
            ? $"{checks} passed in {took}."
            : $"{failed} of {checks} failed in {took}: {string.Join("; ", failures.Select(failure => failure.Title))}");
        return failures.Count == 0 ? 0 : 1;
    }

    private static string Seconds(TimeSpan time) => string.Create(CultureInfo.InvariantCulture,
        $"{time.TotalSeconds,6:0.0} s");
}
