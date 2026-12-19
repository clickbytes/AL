using System.IO.Pipes;
using System.Runtime.Versioning;

namespace AL.Runtime.Broker;

// A connect timeout describes transport availability, before any work is submitted.
[SupportedOSPlatform("windows")]
internal static class BrokerConnector
{
    internal static async Task<NamedPipeClientStream> ConnectAsync(Endpoint endpoint, Request request, CancellationToken ct)
    {
        string name = request.Operation == "status" ? endpoint.StatusName : endpoint.Name;
        var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, Endpoint.Options);
        try
        {
            await ConnectToOwnerAsync(pipe, endpoint, !request.Generation.HasValue, ct);
            return pipe;
        }
        catch
        {
            pipe.Dispose();
            throw;
        }
    }

    private static async Task ConnectToOwnerAsync(NamedPipeClientStream pipe, Endpoint endpoint,
        bool mayStart, CancellationToken ct)
    {
        try { await pipe.ConnectAsync(100, ct); }
        catch (TimeoutException)
        {
            ct.ThrowIfCancellationRequested();
            var action = OwnerElection.Decide(OwnerElection.Inspect(endpoint), mayStart);
            if (action == ConnectionAction.Start) OwnerProcess.Start(endpoint);
            else if (action != ConnectionAction.Wait) throw OwnerElection.Failure(action);
            try { await pipe.ConnectAsync(5000, ct); }
            catch (TimeoutException)
            {
                throw OwnerElection.Failure(OwnerElection.Decide(OwnerElection.Inspect(endpoint), false));
            }
        }
    }
}
