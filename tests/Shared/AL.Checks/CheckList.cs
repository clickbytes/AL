using System.Diagnostics;

namespace AL.Checks;

/// <summary>The checks of one test program, in the order of registration. A failure does not stop the others.</summary>
public sealed class CheckList
{
    private readonly List<Check> checks = [];

    private sealed record Check(string Name, Func<Task> Run, Action? Reset, TimeSpan Limit, bool Always);

    public TextWriter Output { get; init; } = Console.Out;

    /// <summary>What ends the program when a check hangs. The checks of the runner replace it.</summary>
    public Action Stop { get; init; } = static () => Environment.Exit(1);

    /// <summary>Runs after every failed check, for state that all checks of the program share.</summary>
    public Action? AfterFailure { get; init; }

    /// <param name="reset">Restores what this check changes and leaves behind when it fails.</param>
    /// <param name="limit">For a check that may take longer than <see cref="CheckLimits.Check"/>.</param>
    /// <param name="always">Runs also when <c>--only</c> does not name it: a guard over the checks before it.</param>
    public void Add(string name, Action run, Action? reset = null, TimeSpan? limit = null, bool always = false) =>
        Add(name, () => { run(); return Task.CompletedTask; }, reset, limit, always);

    public void Add(string name, Func<Task> run, Action? reset = null, TimeSpan? limit = null, bool always = false)
    {
        if (checks.Any(check => check.Name == name)) throw new ArgumentException($"Two checks are named '{name}'.");
        checks.Add(new(name, run, reset, limit ?? CheckLimits.Check, always));
    }

    /// <summary>
    /// Takes <c>--list</c> and <c>--only &lt;part of a name&gt;</c>. Returns 0 when every check passed, 1 after a
    /// failure and 2 for arguments that select nothing.
    /// </summary>
    public async Task<int> RunAsync(string[] args)
    {
        var list = false;
        string? only = null;
        for (var i = 0; i < args.Length; i++)
        {
            if (args[i] == "--list") list = true;
            else if (args[i] == "--only" && i + 1 < args.Length) only = args[++i];
            else return Refuse($"Unknown argument '{args[i]}'. Use --list or --only <part of a name>.");
        }
        bool Named(Check check) => only is null || check.Name.Contains(only, StringComparison.OrdinalIgnoreCase);
        if (!checks.Any(Named)) return Refuse($"No check has '{only}' in its name. --list shows the names.");
        if (list)
        {
            foreach (var check in checks.Where(Named)) Output.WriteLine(check.Name);
            return 0;
        }
        return await RunAsync(checks.Where(check => check.Always || Named(check)).ToArray());
    }

    private async Task<int> RunAsync(Check[] selected)
    {
        var report = new CheckReport(Output);
        // The first failed check that nothing has restored since: later failures may come from what it left.
        string? unrestored = null;
        var current = "";
        void Crashed(object sender, UnhandledExceptionEventArgs e) => Output.WriteLine($"Crashed during {current}.");
        AppDomain.CurrentDomain.UnhandledException += Crashed;
        foreach (var check in selected)
        {
            current = check.Name;
            var context = SynchronizationContext.Current;
            var time = Stopwatch.StartNew();
            using var watchdog = new Timer(_ =>
            {
                report.Hung(check.Name, check.Limit);
                Stop();
            }, null, check.Limit, Timeout.InfiniteTimeSpan);
            try
            {
                await check.Run();
                report.Passed(check.Name, time.Elapsed);
            }
            catch (Exception failure)
            {
                report.Failed(check.Name, time.Elapsed, failure, unrestored);
                var restored = check.Reset is not null && Try(check.Reset, $"the reset of {check.Name}", report);
                if (AfterFailure is not null) Try(AfterFailure, "the cleanup after a failure", report);
                if (!restored) unrestored ??= check.Name;
            }
            finally { SynchronizationContext.SetSynchronizationContext(context); }
        }
        AppDomain.CurrentDomain.UnhandledException -= Crashed;
        return report.End();
    }

    private static bool Try(Action restore, string what, CheckReport report)
    {
        try { restore(); return true; }
        catch (Exception failure)
        {
            report.Broken(what, failure);
            return false;
        }
    }

    private int Refuse(string reason)
    {
        Output.WriteLine(reason);
        return 2;
    }
}
