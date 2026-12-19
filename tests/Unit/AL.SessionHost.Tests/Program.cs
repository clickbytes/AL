using AL.Session.Transport;
using AL.SessionHost;
using AL.SessionHost.Tests;

using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(15));
var ct = limit.Token;
var a = Guid.NewGuid();
var b = Guid.NewGuid();
var generation = Guid.NewGuid();
var provider = new FakeProvider();
var directory = new SessionDirectory(provider);
Task<Reply> Send(Request r, CancellationToken token = default) =>
    directory.HandleAsync(r, new(r.RequestId, r.Generation, r.Client), r.Op is "read" or "follow",
        token.CanBeCanceled ? token : ct);
Request New(string op, Guid client, Guid id = default, long epoch = 0) =>
    new(op, Guid.NewGuid(), generation, client, id, epoch);
Request Create(string shell = "fake") => New("create", a) with { Text = shell, Rows = 24, Columns = 80 };

Check((await Send(Create("unknown"))).Error == "unsupported_shell");
Check((await Send(Create("missing"))).Error == "shell_unavailable");
Check((await Send(Create() with { Rows = 101 })).Error == "invalid_size");
Check((await Send(Create() with { Columns = 0 })).Error == "invalid_size");
Check(provider.Opened.Count == 0);
var first = (await Send(Create())).Info!;
var second = (await Send(Create())).Info!;
var one = provider.Opened[0];
var two = provider.Opened[1];
Console.WriteLine("PASS invalid shell and size rejected without consuming slots");

await Send(New("attach", b, first.Id));
var wait = Send(New("follow", b, first.Id) with { After = 0 });
await one.Waiting.Task.WaitAsync(ct);
Check((await Send(New("detach", b, first.Id))).Error is null);
Check((await wait.WaitAsync(TimeSpan.FromMilliseconds(500))).Error == "not_attached");
Check(!one.Feed.Task.IsCompleted);
one.Feed.SetResult();
Console.WriteLine("PASS waiting reader cannot prevent detach or observe a later frame");

await Send(New("attach", b, first.Id));
var blocked = Send(New("write", a, first.Id, first.Epoch) with { Text = "block" });
await one.Blocked.Task.WaitAsync(ct);
var take = Send(New("take", b, first.Id, first.Epoch));
Check(!take.IsCompleted);
Check((await Send(New("write", a, second.Id, second.Epoch) with { Text = "ready" })).Error is null);
Check(two.Effects == 1 && !blocked.IsCompleted);
Check((await blocked.WaitAsync(ct)).Error == "input_outcome_unknown");
var writer = (await take).Info!;
Check(writer.CanWrite && writer.Epoch == 2 && one.Effects == 0);
Check((await Send(New("write", a, first.Id, 1) with { Text = "old" })).Error == "stale_epoch");
Check(one.Effects == 0);
Console.WriteLine("PASS blocked write times out, independent session keeps working, stale effect denied");

await Send(New("attach", b, second.Id));
var losing = Send(New("follow", a, second.Id) with { After = 0 });
var gaining = Send(New("follow", b, second.Id) with { After = 0 });
await two.Waiting.Task.WaitAsync(ct);
Check((await Send(New("take", b, second.Id, second.Epoch))).Info is { CanWrite: true, Epoch: 2 });
var readers = await Task.WhenAll(losing, gaining).WaitAsync(TimeSpan.FromMilliseconds(500));
Check(readers[0].Info is { CanWrite: false, Epoch: 2 } && readers[1].Info is { CanWrite: true, Epoch: 2 });
Check(!two.Feed.Task.IsCompleted && readers.All(r => r.Frame is null));
Console.WriteLine("PASS silent PTY wakes both readers on takeover without a new frame");

one.DrainFailed = true;
Check((await Send(New("read", b, first.Id))).Error == "session_closed");
Check(one.Disposals == 1 && two.Disposals == 0);
two.DrainFailed = true;
await directory.ReapAsync();
Check(two.Disposals == 1 && directory.Empty);
Console.WriteLine("PASS read failure and reaper release both failed sessions exactly once");

for (int i = 0; i < 8; i++) Check((await Send(Create())).Info is not null);
Check((await Send(Create())).Error == "session_limit");
Check(provider.Opened.Count == 10);
await directory.ReapAsync(all: true);
Check(directory.Empty && provider.Opened.All(p => p.Disposals == 1));
Console.WriteLine("PASS all eight slots reused and ninth create denied");

long now = 0;
var idle = new OwnerLifetime(directory, () => now);
now = 4999;
Check(!idle.TryExpire() && idle.TryEnter());
idle.Leave();
now += 1;
Check(!idle.TryExpire());
Check(idle.TryEnter());
now += 12000;
Check(!idle.TryExpire());
var retained = (await Send(Create())).Info!;
idle.Leave();
now += 30000;
Check(!idle.TryExpire());
await Send(New("close", a, retained.Id, retained.Epoch));
now += 4999;
Check(!idle.TryExpire());
now++;
Check(idle.TryExpire() && !idle.TryEnter());
Console.WriteLine("PASS idle timer covers short visits, open lanes, detached PTY and final admission");

static void Check(bool success, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
{
    if (!success) throw new InvalidOperationException($"Failed at line {line}");
}
