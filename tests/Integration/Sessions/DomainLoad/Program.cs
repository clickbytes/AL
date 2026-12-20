using System.Diagnostics;
using System.Globalization;
using AL.Session.Client;
using AL.Session.Contracts;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
if (args is ["--idle-matrix"] && Guid.TryParse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE"), out var idleInstance) && idleInstance != Guid.Empty)
{
    await IdleMatrix.RunAsync();
    return;
}
var domains = args is ["--domains"];
if (args.Length != 0 && !domains)
    throw new ArgumentException("Expected no arguments or --domains.");
if (!Guid.TryParse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE"), out var instance) || instance == Guid.Empty)
    throw new InvalidOperationException("Set a unique AL_SESSION_INSTANCE for the isolated lab.");

using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(40));
var ct = budget.Token;
await using var client = await SessionClient.OpenAsync(ct);
if ((await client.ListAsync(ct)).Length != 0)
    throw new InvalidOperationException("Expected an empty lab owner.");

List<SessionInfo> jobs = [];
try
{
    Console.WriteLine($"instance={instance} owner={client.OwnerProcessId} generation={client.Generation} processors={Environment.ProcessorCount}");
    foreach (var tag in new[] { "A", "B" })
    {
        var job = domains && tag == "B"
            ? await client.CreateInDomainAsync("cmd", 96, 25, "background", ct)
            : await client.CreateAsync("cmd", 96, 25, ct);
        jobs.Add(job);
        await client.WriteAsync(job.Id, job.Epoch, $".\\TerminalFixture.exe {tag}\r", ct);
        await WaitFor(job, $"FIXTURE READY token={tag}");
        Console.WriteLine($"job={tag} session={job.Id} cmd={job.ProcessId} epoch={job.Epoch}");
    }
    if (domains) await CheckDomains(1, ct);

    foreach (var job in jobs)
        await client.WriteAsync(job.Id, job.Epoch, "load\r", ct);
    foreach (var job in jobs)
        await WaitFor(job, "LOAD READY cpu=500");

    await Task.Delay(TimeSpan.FromSeconds(2), ct);
    var before = await Measure(500);
    foreach (var job in jobs)
    {
        var applied = await client.SetCpuLimitAsync(job.Id, job.Epoch, 350, ct);
        Require(RequireKnown(applied.RequestedCpuBasisPoints) == 350 &&
            RequireKnown(applied.LocalCpuBasisPoints) == 350, "requested and effective mutation");
    }
    await Task.Delay(TimeSpan.FromSeconds(2), ct);
    var after = await Measure(350);
    if (domains) await CheckDomains(1, ct);
    Require(before > 0 && after > 0 && after < before, "loaded aggregate CPU drops after both limits tighten");
    Console.WriteLine($"aggregate_350_over_500={(after / before):F4}");
}
finally
{
    using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(8));
    foreach (var job in jobs)
        await client.CloseAsync(job.Id, job.Epoch, cleanup.Token);
    Require((await client.ListAsync(cleanup.Token)).Length == 0, "cleanup");
    if (domains) await CheckDomains(0, cleanup.Token);
    Console.WriteLine("cleanup_empty=true");
}

async Task CheckDomains(int reserved, CancellationToken token)
{
    var snapshot = await client.ReadDomainsAsync(token);
    Require(snapshot.RootReservedSlots == 2 * reserved, "shared root reservations");
    var local = snapshot.Domains.Single(domain => domain.Id == "local");
    var background = snapshot.Domains.Single(domain => domain.Id == "background");
    Require(local.ReservedSlots == reserved && background.ReservedSlots == reserved, "individual domain reservations");
    Console.WriteLine($"root_reserved={snapshot.RootReservedSlots} local_reserved={local.ReservedSlots} background_reserved={background.ReservedSlots}");
}

async Task WaitFor(SessionInfo job, string expected)
{
    while (true)
    {
        var frame = (await client.ReadAsync(job.Id, -1, ct)).Frame;
        if (frame is not null && frame.Runs.GroupBy(run => run.Row).Any(row =>
            string.Concat(row.OrderBy(run => run.Column).Select(run => run.Text)).Contains(expected, StringComparison.Ordinal)))
            return;
        await Task.Delay(50, ct);
    }
}

async Task<double> Measure(int cap)
{
    var start = await ReadSamples(cap);
    await Task.Delay(TimeSpan.FromSeconds(8), ct);
    var stop = await ReadSamples(cap);
    var total = 0d;
    for (var index = 0; index < jobs.Count; index++)
    {
        var seconds = Stopwatch.GetElapsedTime(start[index].Tick, stop[index].Tick).TotalSeconds;
        var cpu = TimeSpan.FromTicks(stop[index].Cpu - start[index].Cpu).TotalSeconds;
        Require(seconds >= 7.9 && cpu > 0, "both sustained workloads advance job CPU time");
        total += cpu / seconds;
        Console.WriteLine($"cap={cap} job={index + 1} seconds={seconds:F4} cpu_seconds={cpu:F4} logical_cores={cpu / seconds:F4}");
    }
    Console.WriteLine($"cap={cap} total_logical_cores={total:F4}");
    return total;
}

async Task<(long Tick, long Cpu)[]> ReadSamples(int cap)
{
    var samples = new (long, long)[jobs.Count];
    for (var index = 0; index < jobs.Count; index++)
    {
        var start = Stopwatch.GetTimestamp();
        var snapshot = await client.ReadResourcesAsync(jobs[index].Id, ct);
        var stop = Stopwatch.GetTimestamp();
        Require(RequireKnown(snapshot.RequestedCpuBasisPoints) == cap &&
            RequireKnown(snapshot.LocalCpuBasisPoints) == cap, "matching requested and effective CPU limits");
        Require(RequireKnown(snapshot.ActiveProcesses) == 2, "CMD and one worker in each job");
        samples[index] = (start + (stop - start) / 2, RequireKnown(snapshot.TotalCpuTime100ns));
    }
    return samples;
}

static T RequireKnown<T>(ResourceReading<T> reading) where T : struct =>
    reading is { State: ResourceReadingState.Known, Value: T value } ? value :
        throw new InvalidOperationException($"Expected known resource telemetry, got {reading.State}.");

static void Require(bool condition, string check)
{
    if (!condition) throw new InvalidOperationException(check);
}
