using AL.Contracts;
using AL.Runtime;
using AL.Runtime.Dispatch;
using AL.Runtime.Modules;
using Modules;
using System.Text.Json;

if (OperatingSystem.IsWindows() && args is ["--policy-peer", var instance, var generation])
{
    Environment.ExitCode = await BrokerPolicyPeer.Run(instance, generation);
    return;
}

if (OperatingSystem.IsWindows() && args is ["--endpoint-check", var mode])
{
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
    await EndpointImageChecks.CheckAsync(mode == "renamed", deadline.Token);
    return;
}

if (OperatingSystem.IsWindows() && args is ["--endpoint-peer", var endpointPipe])
{
    using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(30));
    await EndpointImageChecks.ConnectAsync(endpointPipe, deadline.Token);
    return;
}

if (OperatingSystem.IsWindows() && args is ["--receiver-checks"])
{
    using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(4));
    await ReceiverChecks.Run(deadline.Token).WaitAsync(deadline.Token);
    return;
}

if (OperatingSystem.IsWindows() && args is ["--buffered-recovery"])
{
    using var deadline = new CancellationTokenSource(TimeSpan.FromMinutes(4));
    await ExchangeRecovery.Run(deadline.Token).WaitAsync(deadline.Token);
    return;
}

if (OperatingSystem.IsWindows() && args is ["--flow" or "--flow-transport"])
{
    using var flowLimit = new CancellationTokenSource(TimeSpan.FromMinutes(1));
    var flow = args[0] == "--flow" ? BrokerFlow.Run(flowLimit.Token) : BrokerConnectionFlow.Run(flowLimit.Token);
    await flow.WaitAsync(flowLimit.Token);
    return;
}

using var limit = new CancellationTokenSource(15000);
var ct = limit.Token;
if (OperatingSystem.IsWindows() && args is ["--policy-lifecycle"])
{
    await BrokerProcessChecks.Run(ct).WaitAsync(ct);
    return;
}
await TestQueue(ct).WaitAsync(ct);
Console.WriteLine("PASS bounded FIFO, full, queued cancellation, close, drain");
await TestFaults(ct).WaitAsync(ct);
Console.WriteLine("PASS active cancellation, faults, recovery, pre-cancelled");
await TestDelivery(ct).WaitAsync(ct);
Console.WriteLine("PASS grid validation, publication, lifetime, no reflection");
await TestConcurrent(ct).WaitAsync(ct);
Console.WriteLine("PASS concurrent writers, one active call, full accounting");

await TestSubscriberErrors(ct).WaitAsync(ct);
Console.WriteLine("PASS delivery failure, foreign timeout, caller cancellation");

await BudgetModel.Run().WaitAsync(ct);
await WavesDispatch.Run(ct).WaitAsync(ct);
await AuthorizationChecks.Run(ct).WaitAsync(ct);
await ExchangeValidation.Run(ct).WaitAsync(ct);
await BrokerChecks.Run(ct).WaitAsync(ct);
if (OperatingSystem.IsWindows())
{
    OwnerElectionChecks.Run();
    await EndpointImageChecks.Run(ct).WaitAsync(ct);
    await BrokerRecovery.Run(ct).WaitAsync(ct);
    await BrokerPolicyChecks.Run(ct).WaitAsync(ct);
    await BrokerProcessChecks.Run(ct).WaitAsync(ct);
}

static async Task TestSubscriberErrors(CancellationToken ct)
{
    var gate = new GatedHandler();
    foreach (var error in new[] { "delivery_failed", "timeout" })
    {
        var measurement = new Measurement(gate, new LocalPublisher<GridMeasured>(
            new FailingSubscriber(error == "timeout" ? new OperationCanceledException() :
                new InvalidOperationException("private diagnostic"))));
        try { await measurement.HandleAsync(new(2, 1), ct); throw new Exception("Missing error"); }
        catch (ModuleError e) when (e.Message == error) { }
    }
    using var cancel = new CancellationTokenSource();
    var publish = new LocalPublisher<GridMeasured>(new CancelSubscriber(cancel));
    await Cancelled(publish.PublishAsync(new(9),cancel.Token),cancel.Token);
}

static async Task TestQueue(CancellationToken ct)
{
    var gate = new GatedHandler();
    await using var client = new LocalClient<CountCells,int>(gate, 2);
    var active = client.SendAsync(new(1,1), ct);
    await gate.Entered.Task.WaitAsync(ct);
    try
    {
        using var cancel = new CancellationTokenSource();
        var pending = client.SendAsync(new(2,1), cancel.Token);
        var next = client.SendAsync(new(3,1), ct);
        await Rejected(client.SendAsync(new(4,1), ct));
        cancel.Cancel();
        await Cancelled(pending, cancel.Token);
        await Rejected(client.SendAsync(new(5,1), ct));
        var stop = client.DisposeAsync().AsTask();
        Require(!stop.IsCompleted);
        gate.Release.TrySetResult();
        await stop.WaitAsync(ct);
        Require((await active, await next)==(1,3));
        Require(gate.Calls.SequenceEqual([1,3]));
        await Rejected(client.SendAsync(new(6,1), ct));
    }
    finally { gate.Release.TrySetResult(); }
}

static async Task TestFaults(CancellationToken ct)
{
    var gate = new GatedHandler();
    await using var client = new LocalClient<CountCells,int>(gate, 1);
    using var cancel = new CancellationTokenSource();
    var active = client.SendAsync(new(1,1), cancel.Token);
    await gate.Entered.Task.WaitAsync(ct);
    cancel.Cancel();
    await Cancelled(active, cancel.Token);
    await Cancelled(client.SendAsync(new(2,1),cancel.Token), cancel.Token);
    try { await client.SendAsync(new(0,1), ct); throw new Exception("Missing fault"); }
    catch (ModuleError e) when (e.Message=="fault") { }
    Require(await client.SendAsync(new(3,1),ct)==3);
    Require(gate.Calls.SequenceEqual([1,0,3]));
}

static async Task TestDelivery(CancellationToken ct)
{
    await using var host = RuntimeFactory.Create();
    Require(host.Status().Length==0);
    await host.StartAsync(ct);
    Require(host.Status().Select(s=>s.Id).SequenceEqual(["al.grid","al.display"]));
    var receiver=host.Get<DisplayModule>(RuntimeFactory.Display);
    await using var client=RuntimeFactory.Bind(host);
    Require(await client.SendAsync(new(80,24),ct)==1920 && receiver.Last==1920);
    try { await client.SendAsync(new(0,42),ct); throw new Exception("Invalid accepted"); }
    catch (ModuleError e) when (e.Message=="invalid_grid") { }
    Require(receiver.Last==1920);
    Require(await client.SendAsync(new(32767,32767),ct)==1073676289 && receiver.Last==1073676289);
    var evt = new GridMeasured(receiver.Last);
    byte[] data = JsonSerializer.SerializeToUtf8Bytes(evt,TerminalJson.Default.GridMeasured);
    Require(!JsonSerializer.IsReflectionEnabledByDefault &&
            JsonSerializer.Deserialize(data,TerminalJson.Default.GridMeasured)==evt);
    await client.DisposeAsync();
    await host.DisposeAsync();
    Require(host.Status().Length==0);
    try { await receiver.OnAsync(new(17),ct); throw new Exception("Stopped subscriber"); }
    catch (ModuleError e) when (e.Message=="module_stopped") { }
}

static async Task TestConcurrent(CancellationToken ct)
{
    var gate = new GatedHandler();
    await using var client = new LocalClient<CountCells,int>(gate,4);
    var first = client.SendAsync(new(1,1),ct);
    await gate.Entered.Task.WaitAsync(ct);
    Task<int>[] requests;
    try
    {
        requests = await Task.WhenAll(Enumerable.Range(2,64).Select(i => Task.Factory.StartNew(
            () => client.SendAsync(new(i,1),ct),ct,TaskCreationOptions.DenyChildAttach,TaskScheduler.Default)));
        Require(requests.Count(r=>r.IsFaulted)==60);
    }
    finally { gate.Release.TrySetResult(); }
    Require(await first==1);
    int completed=0, refused=0;
    for (int i=0; i<requests.Length; i++)
    {
        try { Require(await requests[i]==i+2); completed++; }
        catch (ModuleError e) when(e.Message=="not_admitted") { refused++; }
    }
    Require(completed==4 && refused==60 && gate.Calls.Distinct().Count()==5);
}

static async Task Rejected(Task task)
{
    try { await task; throw new Exception("Expected bounded refusal"); }
    catch (ModuleError e) when(e.Message=="not_admitted") { }
}

static async Task Cancelled(Task task,CancellationToken token)
{
    try { await task; throw new Exception("Expected cancellation"); }
    catch (OperationCanceledException e) when(e.CancellationToken==token) { }
}

static void Require(bool condition)
{
    if (!condition) throw new Exception("Invariant failed");
}

internal sealed class GatedHandler : IHandler<CountCells,int>
{
    public readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public List<int> Calls { get; } = [];

    public async Task<int> HandleAsync(CountCells query,CancellationToken ct)
    {
        Calls.Add(query.Columns);
        if (query.Columns == 1)
        {
            Entered.TrySetResult();
            await Release.Task.WaitAsync(ct);
        }
        if (query.Columns == 0) throw new ModuleError("fault");
        return query.Columns;
    }
}

internal sealed class FailingSubscriber(Exception failure) : ISubscriber<GridMeasured>
{
    public Task OnAsync(GridMeasured message, CancellationToken ct) => Task.FromException(failure);
}

internal sealed class CancelSubscriber(CancellationTokenSource cancel) : ISubscriber<GridMeasured>
{
    public Task OnAsync(GridMeasured message, CancellationToken ct)
    {
        cancel.Cancel();
        return Task.FromCanceled(ct);
    }
}
