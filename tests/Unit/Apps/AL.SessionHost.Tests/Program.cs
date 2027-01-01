using AL.Session.Contracts;
using AL.Session.Transport;
using AL.SessionHost;
using AL.SessionHost.Tests;

if (AgentProbe.Requested)
{
    AgentProbe.Run(args);
    return;
}

if (Environment.GetEnvironmentVariable(HostFailureLogChecks.CrashProbe) is { } crashLog)
{
    await HostFailureLogChecks.DieAsync(crashLog);
    return;
}

if (ExtensionWorkerStandIn.Requested)
{
    await ExtensionWorkerStandIn.RunAsync();
    return;
}

if (args is [ManyTerminalChecks.Alone])
{
    await ManyTerminalChecks.RunAsync();
    return;
}

WriterLeaseChecks.Run();
await FramePaceChecks.RunAsync();
await ControlHandlerChecks.RunAsync();
await SessionEventChecks.RunAsync();
await ExtensionPreviewChecks.RunAsync();
await RecoveryFolderChecks.RunAsync();
await CreationChecks.RunAsync();
await ResourceControlChecks.RunAsync();
await AgentAdmissionChecks.RunAsync();
await AgentLaunchChecks.RunAsync();
await ShellLaunchChecks.RunAsync();
await ManyTerminalChecks.RunAsync();
await StoppingChecks.RunAsync();
await SignalChecks.RunAsync();
await IdleChecks.RunAsync();
await OpenPasteChecks.RunAsync();
await AgentRunChecks.RunAsync();
await FailureIsolationChecks.RunAsync();
await RequestFailureChecks.RunAsync();
await ClientLimitChecks.RunAsync();
await EndedSessionChecks.RunAsync();
await HostFailureLogChecks.RunAsync();
await ConnectionRefusalChecks.RunAsync();
await ExecutableGuardChecks.RunAsync();
await ExtensionWorkerChecks.RunAsync();
Console.WriteLine("PASS agent profiles: refusals, separate environments, resume, limits, admission and mapping");

// The limits guard against a hang. They do not measure speed.
using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(60));
var ct = limit.Token;
var a = Guid.NewGuid();
var b = Guid.NewGuid();
var generation = Guid.NewGuid();
var provider = new FakeProvider();
var directory = new SessionDirectory(provider);
Task<Reply> Send(Request r, CancellationToken token = default) =>
    directory.HandleAsync(r, new(r.RequestId, r.Generation, r.Client), r.Op is "read",
        token.CanBeCanceled ? token : ct);
Request New(string op, Guid client, Guid id = default, long epoch = 0) =>
    new(op, Guid.NewGuid(), generation, client, id, epoch);
Request Create(string shell = "fake") => New("create", a) with { Text = shell, Rows = 24, Columns = 80 };

var extensionStart = New("extensions.start", a) with
{
    Extension = new(@"C:\fixture", new string('A', 64), new string('B', 64), [])
};
var extensionCall = New("extensions.call", a) with
{
    Extension = new(Generation: Guid.NewGuid(), CapabilityId: "fixture.status", Payload: [])
};
var extensionStop = New("extensions.stop", a) with
{
    Extension = new(Generation: Guid.NewGuid())
};
foreach (var extensionRequest in new[] { extensionStart, extensionCall, extensionStop })
{
    using var stream = new MemoryStream();
    await Wire.SendAsync(stream, extensionRequest, ct);
    stream.Position = 0;
    var copy = await Wire.ReadRequestAsync(stream, ct);
    Check(CommandPolicy.Check(copy, data: false) is null);
}
Check(CommandPolicy.Check(extensionCall with { Extension = extensionCall.Extension! with { Payload = null } },
    data: false) == "invalid_extension_request");
Console.WriteLine("PASS extension control wire shapes, including empty permissions and payload");

Check((await Send(Create("unknown"))).Error == "unsupported_shell");
Check((await Send(Create("missing"))).Error == "shell_unavailable");
Check((await Send(Create("start-fails"))).Error == "shell_start_failed");
Check((await Send(New("create.cli", a) with { Columns = 80, Rows = 24 })).Error == "invalid_cli_launch");
var corruptLaunch = new AL.Session.Contracts.CliLaunchRequest("generic", @"C:\test\dummy.exe",
    false, null, null, 1024, DateTime.UnixEpoch, new string('A', 64), ["x\0y"], @"C:\test");
Check((await Send(New("create.cli", a) with { Cli = corruptLaunch, Columns = 80, Rows = 24 })).Error == "invalid_cli_launch");
Check((await Send(Create() with { Cli = corruptLaunch })).Error == "unexpected_cli");

Check((await Send(Create() with { Rows = 101 })).Error == "invalid_size");
Check((await Send(Create() with { Columns = 0 })).Error == "invalid_size");
Check(provider.Opened.Count == 0);
var first = (await Send(Create())).Info!;
var second = (await Send(Create())).Info!;
var one = provider.Opened[0];
var two = provider.Opened[1];
Console.WriteLine("PASS invalid shell and size rejected without consuming slots");

var readResources = New("resources", a, first.Id);
var setCpu = New("resources.limits", a, first.Id, first.Epoch) with { Limits = TerminalJobLimits.Economical with { CpuBasisPoints = 350 } };
Check((await Send(readResources)).Resources?.LocalCpuBasisPoints.Value == 500);
Check((await Send(readResources with { Client = b })).Error == "not_attached");
Check((await Send(setCpu with { Limits = new(4001, null, null) })).Error == "invalid_limits");
Check((await Send(setCpu with { Text = "350" })).Error == "invalid_limits");
Check((await Send(setCpu with { Epoch = first.Epoch + 1 })).Error == "stale_epoch");
Check((await Send(setCpu)).Resources?.LocalCpuBasisPoints.Value == 350);
await Send(New("attach", b, first.Id));
Check((await Send(readResources with { Client = b })).Resources?.LocalCpuBasisPoints.Value == 350);
Check((await Send(setCpu with { Client = b })).Error == "observer");
Check((await Send(setCpu with { Limits = TerminalJobLimits.Economical })).Resources?.RequestedCpuBasisPoints.Value == 500);
Console.WriteLine("PASS resource telemetry membership, write lease, cap boundary and readback");


await Send(New("attach", b, first.Id));
var wait = Send(New("read", b, first.Id) with { After = 0 });
await one.Waiting.Task.WaitAsync(ct);
Check((await Send(New("detach", b, first.Id))).Error is null);
Check((await wait.WaitAsync(TimeSpan.FromSeconds(5))).Error == "not_attached");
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
var losing = Send(New("read", a, second.Id) with { After = 0 });
var gaining = Send(New("read", b, second.Id) with { After = 0 });
await two.Waiting.Task.WaitAsync(ct);
Check((await Send(New("take", b, second.Id, second.Epoch))).Info is { CanWrite: true, Epoch: 2 });
var readers = await Task.WhenAll(losing, gaining).WaitAsync(TimeSpan.FromSeconds(5));
Check(readers[0].Info is { CanWrite: false, Epoch: 2 } && readers[1].Info is { CanWrite: true, Epoch: 2 });
Check(!two.Feed.Task.IsCompleted && readers.All(r => r.Frame is null));
Console.WriteLine("PASS silent PTY wakes both readers on takeover without a new frame");

Check((await Send(New("claim", a, first.Id, 2))).Info is { CanWrite: false, Epoch: 2 });
Check((await Send(New("detach", b, first.Id))).Error is null);
Check((await Send(New("claim", b, first.Id, 3))).Error == "not_attached");
Check((await Send(New("claim", a, first.Id, 2))).Error == "stale_epoch");
Check((await Send(New("claim", a, first.Id, 3))).Info is { CanWrite: true, Epoch: 4 });
Check((await Send(New("claim", a, first.Id, 4))).Info is { CanWrite: true, Epoch: 4 });
await Send(New("attach", b, first.Id));
Console.WriteLine("PASS conditional claim requires membership, current epoch and vacant writer");
await Send(New("detach", a, first.Id));
await Send(New("attach", a, first.Id));
var attempts = await Task.WhenAll(new[] { a, b }.Select(client =>
    Task.Run(() => Send(New("claim", client, first.Id, 5)), ct)));
Check(attempts.Count(r => r.Info is { CanWrite: true, Epoch: 6 }) == 1 &&
      attempts.Count(r => r.Error == "stale_epoch") == 1);
Console.WriteLine("PASS two clients claiming a free terminal get one writer");

one.DrainFailed = true;
Check((await Send(New("read", b, first.Id))).Error == "session_closed");
Check(one.Disposals == 1 && two.Disposals == 0);
two.DrainFailed = true;
await directory.ReapAsync();
Check(two.Disposals == 1 && directory.Empty);
Console.WriteLine("PASS read failure and reaper release both failed sessions exactly once");

for (int i = 0; i < 32; i++) Check((await Send(Create())).Info is not null);
Check((await Send(Create())).Error == "session_limit");
Check(provider.Opened.Count == 34);
await directory.ReapAsync(all: true);
Check(directory.Empty && provider.Opened.All(p => p.Disposals == 1));
Console.WriteLine("PASS all 32 slots reused and 33rd create denied");

var domains = New("domains", a);
var background = Create() with { Op = "create.domain", Domain = "background" };
Check((await Send(background with { Domain = "missing" })).Error == "invalid_domain");
Check((await Send(background with { Domain = null })).Error == "invalid_domain");
Check((await Send(Create() with { Domain = "background" })).Error == "unexpected_domain");
Check((await Send(background with { Text = "start-fails" })).Error == "shell_start_failed");
var emptyDomains = await Send(domains);
Check(emptyDomains is { RootSlotLimit: 32, RootReservedSlots: 0 });
Check(emptyDomains.Domains!.Single(item => item.Id == "local") is { SlotLimit: 32, ReservedSlots: 0, EffectiveSlotLimit: 32 });
Check(emptyDomains.Domains!.Single(item => item.Id == "background") is { SlotLimit: 16, ReservedSlots: 0, EffectiveSlotLimit: 16 });

var backgroundWriter = (await Send(background)).Info!;
for (int i = 0; i < 15; i++) Check((await Send(background)).Info is not null);
Check((await Send(background)).Error == "session_limit");
var localReply = await Send(Create());
Check(localReply is { Domains: null, RootSlotLimit: null, RootReservedSlots: null });
var localWriter = localReply.Info!;
for (int i = 0; i < 15; i++) Check((await Send(Create() with { Op = "create.domain", Domain = "local" })).Info is not null);
Check((await Send(Create())).Error == "session_limit");
var fullDomains = await Send(domains);
Check(fullDomains is { RootSlotLimit: 32, RootReservedSlots: 32 } &&
    fullDomains.Domains!.All(item => item.ReservedSlots == 16));

var limitBackground = New("domains.limit", a, backgroundWriter.Id, backgroundWriter.Epoch) with { Domain = "background", Text = "1" };
Check((await Send(limitBackground)).Error == "domain_limit_in_use");
foreach (var refused in (string[])["0", "08", "17", "100", "-1"])
    Check((await Send(limitBackground with { Text = refused })).Error == "invalid_domain_limit");
Check((await Send(limitBackground with { Text = "16" })).Error is null);
Check((await Send(limitBackground with { Domain = "local" })).Error == "domain_mismatch");
Check((await Send(limitBackground with { Epoch = backgroundWriter.Epoch + 1 })).Error == "stale_epoch");
Check((await Send(limitBackground with { Client = b })).Error == "not_attached");
await Send(New("attach", b, backgroundWriter.Id));
Check((await Send(limitBackground with { Client = b })).Error == "observer");
var limitLocal = New("domains.limit", a, localWriter.Id, localWriter.Epoch) with { Domain = "local", Text = "16" };
Check((await Send(limitLocal with { Text = "33" })).Error == "invalid_domain_limit");
var reduced = await Send(limitLocal);
Check(reduced is { Error: null, RootSlotLimit: 32, RootReservedSlots: 32 } &&
    reduced.Domains!.All(item => item is { SlotLimit: 16, ReservedSlots: 16, EffectiveSlotLimit: 16 }));

Check((await Send(New("close", a, backgroundWriter.Id, backgroundWriter.Epoch))).Error is null);
Check((await Send(Create())).Error == "session_limit");
Check((await Send(background)).Info is not null);
await directory.ReapAsync(all: true);
var afterDomains = await Send(domains);
Check(afterDomains.RootReservedSlots == 0 && afterDomains.Domains!.All(item => item.ReservedSlots == 0));
Console.WriteLine("PASS local and background ceilings share 32 root slots, with authenticated in-domain updates and no leaked reservations");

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
