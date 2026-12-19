using System.Diagnostics;
using AL.Session.Client;
using AL.Session.Contracts;

if (args.Length != 0 || !Guid.TryParse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE"), out var instance)
    || instance == Guid.Empty || !File.Exists(Path.Combine(AppContext.BaseDirectory, "reap.enabled")))
    return 2;

using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(45));
var ct = limit.Token;
await using var left = await SessionClient.OpenAsync(ct);
await using var right = await SessionClient.OpenAsync(ct);
Check(left.Generation == right.Generation && left.OwnerProcessId == right.OwnerProcessId &&
      left.OwnerStartedUtcTicks == right.OwnerStartedUtcTicks && (await left.ListAsync(ct)).Length == 0, "fresh");
Console.WriteLine($"owner {left.OwnerProcessId} {left.OwnerStartedUtcTicks} {left.Generation}");
var all = new List<Shell>();
try
{
    var a = await OpenAsync(left);
    var b = await OpenAsync(right);
    await InventoryAsync(a, b);
    await Task.WhenAll(EchoAsync(a, "FIRST"), EchoAsync(b, "FIRST"));
    try
    {
        await right.CreateAsync("cmd", 80, 24, ct);
        throw new InvalidOperationException("ninth admitted");
    }
    catch (InvalidOperationException ex) when (ex.Message == "session_limit") { }
    await InventoryAsync(a, b);
    Console.WriteLine("PASS eight distinct sessions and ninth refused");

    var exit = ExitAsync(a);
    await EchoAsync(b, "DURING");
    await exit;
    var timer = Stopwatch.StartNew();
    var c = await OpenAsync(left, timer);
    var elapsed = timer.ElapsedMilliseconds;
    Check(elapsed <= 5000 && all.Select(s => s.Info.Id).Distinct().Count() == 12, "reuse");
    Console.WriteLine($"PASS four natural exits and four replacements in {elapsed} ms");
    await InventoryAsync(c, b);
    await Task.WhenAll(EchoAsync(c, "AFTER"), EchoAsync(b, "AFTER"));
    await Task.WhenAll(CloseAsync(c), CloseAsync(b));
    Check((await left.ListAsync(ct)).Length == 0 && (await right.ListAsync(ct)).Length == 0, "empty");
    Console.WriteLine("PASS fresh replies and twelve process exits");
    return 0;
}
finally
{
    foreach (var shell in all) shell.Process.Dispose();
}

async Task<Shell[]> OpenAsync(SessionClient client, Stopwatch? reuse = null)
{
    var group = new List<Shell>();
    while (group.Count < 4)
    {
        SessionInfo info;
        try { info = await client.CreateAsync("cmd", 80, 24, ct); }
        catch (InvalidOperationException ex) when (ex.Message == "session_limit" && reuse?.ElapsedMilliseconds < 5000)
        {
            await Task.Delay(25, ct);
            continue;
        }
        var process = Process.GetProcessById(info.ProcessId);
        var shell = new Shell(client, info, process);
        all.Add(shell);
        group.Add(shell);
        Check(process.StartTime.ToUniversalTime().Ticks == info.StartedUtcTicks && info.CanWrite, "identity");
        Console.WriteLine($"shell {info.Id} {info.ProcessId} {info.StartedUtcTicks}");
    }
    return group.ToArray();
}

async Task InventoryAsync(Shell[] a, Shell[] b)
{
    foreach (var client in new[] { left, right })
    {
        var list = await client.ListAsync(ct);
        Check(list.Length == 8 && list.Select(s => s.ProcessId).Distinct().Count() == 8, "inventory");
        foreach (var s in a.Concat(b))
            Check(list.Single(x => x.Id == s.Info.Id) == (s.Info with { CanWrite = s.Client == client }), "rights");
    }
}

async Task EchoAsync(Shell[] group, string step)
{
    foreach (var s in group)
    {
        string id = $"{step}_{s.Info.Id:N}";
        await s.Client.WriteAsync(s.Info.Id, s.Info.Epoch, $"echo AL^_{id}\r", ct);
        while (true)
        {
            var frame = (await s.Client.ReadAsync(s.Info.Id, -1, ct)).Frame!;
            if (frame.Runs.Any(run => run.Text.Contains("AL_" + id, StringComparison.Ordinal))) break;
            await Task.Delay(25, ct);
        }
    }
}

async Task ExitAsync(Shell[] group)
{
    foreach (var s in group)
        await s.Client.WriteAsync(s.Info.Id, s.Info.Epoch, "exit\r", ct);
    await Task.WhenAll(group.Select(s => s.Process.WaitForExitAsync(ct)));
}

async Task CloseAsync(Shell[] group)
{
    foreach (var s in group) await s.Client.CloseAsync(s.Info.Id, s.Info.Epoch, ct);
    await Task.WhenAll(group.Select(s => s.Process.WaitForExitAsync(ct)));
}

static void Check(bool success, string label)
{
    if (!success) throw new InvalidOperationException(label);
}

internal sealed record Shell(SessionClient Client, SessionInfo Info, Process Process);
