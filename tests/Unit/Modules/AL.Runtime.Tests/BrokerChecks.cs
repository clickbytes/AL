using AL.Runtime.Authorization;
using AL.Contracts;
using AL.Runtime;
using AL.Runtime.Broker;
using AL.Runtime.ConsoleApi;
using Modules;
using System.Buffers.Binary;
using System.Text;
using System.Text.Json;

internal static class BrokerChecks
{
    internal static async Task Run(CancellationToken ct)
    {
        Guid instance = Guid.NewGuid();
        var status = new Request(1, instance, null, Guid.NewGuid(), 7, "status", null, 1500);
        await Framing(status, ct);
        Console.WriteLine("PASS bounded framing, strict members, truncation, duplicate keys");
        await Validation(status, ct);
        Console.WriteLine("PASS protocol, peer, budget, identity, generation, correlation, response schema, concurrent snapshots");
        if (OperatingSystem.IsWindows())
        {
            await BrokerPressure.Run(ct);
            Console.WriteLine("PASS uncooperative handler holds admission after timeout, live status, disconnect and drain");
        }
    }

    private static void Check(bool value)
    {
        if (!value) throw new Exception("Broker invariant failed");
    }

    private static async Task Framing(Request status, CancellationToken ct)
    {
        using var pipe = new MemoryStream();
        await Wire.WriteAsync(pipe, status, Wire.Json.Request, ct);
        pipe.Position = 0;
        Check(status == await Wire.ReadAsync(pipe, Wire.Json.Request, ct));
        var json = Encoding.UTF8.GetString(pipe.ToArray()[4..]);
        foreach (var invalid in new[] { "null", "[]", "{}", "{", json.Replace("\"protocol\":1", "\"protocol\":1,\"protocol\":2"),
            json.Replace("\"protocol\":1", "\"permission\":true,\"protocol\":1"), json.Replace("\"budgetMs\":1500", "\"budgetMs\":\"1\"") })
        {
            byte[] data = Encoding.UTF8.GetBytes(invalid);
            await Reject(data.Length, data, "invalid_json");
        }
        foreach (int length in new[] { 0, -1, 4097, int.MaxValue }) await Reject(length, [], "frame_size");
        await Reject(4096, [1,2], "eof");

        async Task Reject(int length, byte[] bytes, string error)
        {
            byte[] raw = new byte[bytes.Length + 4];
            BinaryPrimitives.WriteInt32LittleEndian(raw, length);
            bytes.CopyTo(raw, 4);
            using var corrupt = new MemoryStream(raw);
            try { await Wire.ReadAsync(corrupt, Wire.Json.Request, ct); throw new Exception("Invalid frame accepted"); }
            catch (ModuleError e) when (error == e.Message) { }
            catch (EndOfStreamException) when (error == "eof") { }
        }
    }

    private static async Task Validation(Request status, CancellationToken ct)
    {
        await using var host = RuntimeFactory.Create();
        await host.StartAsync(ct);
        await using var broker = new BrokerSession(status.Instance, host);
        var peer = new AuthenticatedPeer(7, 100);
        broker.Policy.Bootstrap(peer, BrokerPermission.Status | BrokerPermission.Measure);
        (Request Call, string Code)[] errors =
        [
            (status with { ClientPid = 8 }, "unknown_peer"),
            (status with { Instance = Guid.NewGuid() }, "wrong_instance"),
            (status with { Protocol = 2 }, "protocol_mismatch"),
            (status with { Generation = Guid.NewGuid() }, "stale_generation"),
            (status with { RequestId = Guid.Empty }, "invalid_request"),
            (status with { BudgetMs = 0 }, "invalid_request"),
            (status with { BudgetMs = 2001 }, "invalid_request"),
            (status with { Operation = "execute" }, "invalid_request"),
            (status with { Grid = new(1, 1) }, "invalid_request"),
            (status with { Operation = "measure" }, "invalid_request"),
            (status with { Operation = "measure", Grid = new(0, 9) }, "invalid_grid")
        ];
        foreach (var (bad, expected) in errors)
        {
            var refusal = await broker.HandleAsync(bad, peer, ct);
            Check(refusal.Result == null && refusal.Error == expected);
        }

        var valid = await broker.HandleAsync(status, peer, ct);
        BrokerClient.Validate(status, valid, Environment.ProcessId);
        foreach (var wrong in new[] { valid with { RequestId = Guid.NewGuid() },
            valid with { Instance = Guid.NewGuid() }, valid with { OwnerPid = 0 },
            valid with { Generation = Guid.Empty }, valid with { Result = null }, valid with { Error = "forged" } })
            Reject(status, wrong);
        var measure = status with { Operation = "measure", Grid = new(1,2) };
        Reject(measure, valid);
        foreach (string value in new[] { "{}", """{"cells":2}""", """{"cells":2,"displayed":1}""",
            """{"cells":1,"displayed":1}""", """{"cells":2,"displayed":2,"extra":3}""",
            """{"cells":2,"displayed":2,"cells":2}""" })
        {
            using var doc = JsonDocument.Parse(value);
            Reject(measure, valid with { Result = doc.RootElement });
        }
        for (int batch = 0; batch < 8; batch++)
        {
            await Task.WhenAll(Enumerable.Range(1 + batch * 8, 8).Select(async i =>
            {
                var query = measure with { Generation = valid.Generation, RequestId = Guid.NewGuid(), Grid = new(i, 2) };
                var reply = await broker.HandleAsync(query, peer, ct);
                BrokerClient.Validate(query, reply, Environment.ProcessId);
                var result = reply.Result!.Value;
                Check(result.GetProperty("cells").GetInt32() == 2*i &&
                    result.GetProperty("displayed").GetInt32() == 2*i);
            }));
        }

        static void Reject(Request request, Reply reply)
        {
            try { BrokerClient.Validate(request, reply, Environment.ProcessId); throw new Exception("Accepted"); }
            catch (ModuleError e) when (e.Message == "invalid_reply") { }
        }
    }
}
