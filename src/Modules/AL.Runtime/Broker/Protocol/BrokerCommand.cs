using AL.Runtime.ConsoleApi;
using AL.Runtime.Modules;
using Modules;
using System.Runtime.Versioning;
using System.Text.Json;

namespace AL.Runtime.Broker;

[SupportedOSPlatform("windows")]
internal static class BrokerCommand
{
    internal static async Task RunAsync(string[] args, CancellationToken ct)
    {
        if (args.Length < 2 || !Guid.TryParseExact(args[1], "D", out var id) || id == Guid.Empty)
            throw new ModuleError("usage");
        var endpoint = new Endpoint(id);
        bool controlled = args is ["serve", _, "--idle-ms", _, "--policy-stdin"];
        if (controlled || args is ["serve", _] or ["serve", _, "--idle-ms", _])
        {
            int idle = 3000;
            if (args.Length >= 4 && (!int.TryParse(args[3], out idle) || idle is < 1000 or > 120000))
                throw new ModuleError("usage");
            if (controlled) OwnerPolicyInput.Validate();
            await BrokerServer.RunAsync(endpoint, TimeSpan.FromMilliseconds(idle), ct, controlled);
            return;
        }
        if (args is not ["broker", _, "status" or "measure", ..]) throw new ModuleError("usage");

        Guid? generation = null;
        int? version = null;
        for (int i = 3; i < args.Length; i += 2)
        {
            if (i + 1 == args.Length) throw new ModuleError("usage");
            if (args[i] == "--generation" && generation is null &&
                Guid.TryParseExact(args[i + 1], "D", out var value) && value != Guid.Empty)
                generation = value;
            else if (args[i] == "--version" && version is null && int.TryParse(args[i + 1], out int v))
                version = v;
            else throw new ModuleError("usage");
        }
        var grid = args[2] == "measure" ? await Input.ReadAsync(ct) : null;
        if (grid != null) GridModule.Validate(grid);
        var request = new Request(version ?? BrokerSession.Version, id, generation, Guid.NewGuid(),
            Environment.ProcessId, args[2], grid, BrokerSession.MaxBudgetMs);
        try
        {
            var reply = await BrokerClient.CallAsync(endpoint, request, ct);
            Console.WriteLine(JsonSerializer.Serialize(reply, Wire.Json.Reply));
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new ModuleError("timeout");
        }
        catch (IOException) { throw new ModuleError("connection_lost"); }
        catch (UnauthorizedAccessException) { throw new ModuleError("unknown_peer"); }
    }
}
