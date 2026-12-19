using AL.Runtime.Authorization;
using AL.Contracts;
using AL.Runtime.Composition;
using AL.Runtime.ConsoleApi;
using AL.Runtime.Dispatch;
using AL.Runtime.Modules;
using Modules;
using System.Text.Json;

namespace AL.Runtime.Broker;

internal sealed record ReadMeasurement(CountCells Grid) : IQuery<Measured>;

internal sealed class MeasureAndRead(Measurement measure, DisplayModule display)
    : IHandler<ReadMeasurement,Measured>
{
    public async Task<Measured> HandleAsync(ReadMeasurement request, CancellationToken ct)
    {
        int cells = await measure.HandleAsync(request.Grid, ct);
        // No next writer may publish between this measurement and the display read.
        return new(cells, display.Last);
    }
}

internal sealed class BrokerSession : IAsyncDisposable
{
    internal const int Version = 1;
    internal const int MaxMeasurements = 8;
    internal const int MaxBudgetMs = 2000;
    internal Guid Generation { get; } = Guid.NewGuid();
    private readonly Guid instance;
    private readonly ModuleHost host;
    internal BrokerAuthorization Policy { get; }
    private readonly LocalClient<AuthorizedMeasurement,Measured> client;

    internal BrokerSession(Guid instance, ModuleHost host, IHandler<ReadMeasurement,Measured> handler)
    {
        this.instance = instance;
        this.host = host;
        Policy = new BrokerAuthorization(Generation);
        client = new(new AuthorizedHandler(Policy, handler), RuntimeFactory.Capacity);
    }
    internal int Outstanding => client.Outstanding;
    internal bool IsIdle => Outstanding == 0;

    internal BrokerSession(Guid instance, ModuleHost host)
        : this(instance, host, new MeasureAndRead(RuntimeFactory.CreateMeasurement(host),
            host.Get<DisplayModule>(RuntimeFactory.Display))) { }

    internal async Task<Reply> HandleAsync(Request request, AuthenticatedPeer peer, CancellationToken ct)
    {
        var reply = new Reply(instance, Environment.ProcessId, Generation, request.RequestId);
        try
        {
            Validate(request, peer.ProcessId);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(request.BudgetMs);
            return reply with { Result = await ExecuteAsync(request, peer, timeout.Token) };
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return reply with { Error = "timeout" };
        }
        catch (ModuleError e) { return reply with { Error = e.Message }; }
    }

    private void Validate(Request request, int peer)
    {
        if (request.ClientPid != peer) throw new ModuleError("unknown_peer");
        if (request.Protocol != Version) throw new ModuleError("protocol_mismatch");
        if (request.Instance != instance) throw new ModuleError("wrong_instance");
        if (request.Generation is Guid expected && expected != Generation)
            throw new ModuleError("stale_generation");
        if (request.RequestId == Guid.Empty || request.BudgetMs is < 1 or > MaxBudgetMs)
            throw new ModuleError("invalid_request");
    }

    private async Task<JsonElement> ExecuteAsync(Request request, AuthenticatedPeer peer, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var json = ResponseJson.Default;
        if (request is { Operation: "status", Grid: null })
        {
            var read = Policy.Capture(peer, BrokerPermission.Status, request.Generation);
            var status = Policy.Execute(read, () => new RuntimeStatus(Version,
                JsonSerializer.IsReflectionEnabledByDefault, RuntimeFactory.Capacity, host.Status()));
            return JsonSerializer.SerializeToElement(status, json.RuntimeStatus);
        }
        if (request is not { Operation: "measure", Grid: { } grid })
            throw new ModuleError("invalid_request");
        GridModule.Validate(grid);
        var lease = Policy.Capture(peer, BrokerPermission.Measure, request.Generation);
        var work = new AuthorizedMeasurement(new(grid), lease);
        var result = await client.SendWhenReadyAsync(work, MaxMeasurements, ct).WaitAsync(ct);
        ct.ThrowIfCancellationRequested();
        return JsonSerializer.SerializeToElement(result, json.Measured);
    }

    public ValueTask DisposeAsync() => client.DisposeAsync();
}
