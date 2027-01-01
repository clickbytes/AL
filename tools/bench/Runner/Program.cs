using AL.Bench;
using AL.Session.Client;

if (args is ["--live", var name, var host])
{
    using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(3));
    await LiveMeasurement.RunAsync(name, int.Parse(host, System.Globalization.CultureInfo.InvariantCulture), timeout.Token);
    return 0;
}

// Runs the steps of a plan one after another and prints a line for each: its number, the seconds, ok or failed.
if (args.Length != 1) return 2;
var steps = Step.Read(args[0]);
using var overall = new CancellationTokenSource(TimeSpan.FromHours(3));
// Held for the whole plan, because a host without clients and terminals ends after a few seconds.
await using var client = await SessionClient.OpenAsync(overall.Token);
for (var number = 0; number < steps.Length; number++)
{
    var step = steps[number];
    using var limit = CancellationTokenSource.CreateLinkedTokenSource(overall.Token);
    limit.CancelAfter(TimeSpan.FromMinutes(20));
    await using IShellTerminal terminal = step.InAl
        ? await HostTerminal.OpenAsync(client, step.Folder, limit.Token)
        : ConsoleTerminal.Open(step.Folder);
    var (seconds, succeeded) = await Measurement.RunAsync(terminal, step.Command, limit.Token);
    if (!succeeded)
        Console.Error.WriteLine($"Step {number} failed. The terminal showed last:\n"
            + await terminal.RecentAsync(limit.Token));
    Console.WriteLine(FormattableString.Invariant($"{number}\t{seconds:F4}\t{(succeeded ? "ok" : "failed")}"));
}
return 0;
