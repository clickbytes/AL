using AL.Runtime;
using AL.Runtime.Authorization;
using AL.Runtime.Broker;
using AL.Runtime.Modules;
using Modules;
using System.Diagnostics;
using System.Runtime.Versioning;

[SupportedOSPlatform("windows")]
internal static class BrokerProcessChecks
{
    internal static async Task Run(CancellationToken ct)
    {
        var endpoint = new Endpoint(Guid.NewGuid());
        await using var host = RuntimeFactory.Create();
        await host.StartAsync(ct);
        var display = host.Get<DisplayModule>(RuntimeFactory.Display);
        await using var session = new BrokerSession(endpoint.Instance, host);
        using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var listener = BrokerServer.ListenAsync(endpoint, session, TimeSpan.FromSeconds(5), lifetime.Token);
        using var client = new Process
        {
            StartInfo = new ProcessStartInfo(endpoint.Executable)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                ArgumentList = { "--policy-peer", endpoint.Instance.ToString("D"), session.Generation.ToString("D") }
            }
        };
        bool started = false;
        try
        {
            started = client.Start();
            if (!started || client.Id == Environment.ProcessId) throw new Exception("Test child unavailable");
            var peer = new AuthenticatedPeer(client.Id, client.StartTime.ToUniversalTime().Ticks);
            async Task Step(string expected, int last)
            {
                await client.StandardInput.WriteLineAsync("next");
                var reply = await client.StandardOutput.ReadLineAsync(ct);
                if (reply != expected || display.Last != last)
                    throw new Exception($"Expected {expected} and display {last}, observed {reply} and {display.Last}");
            }

            await Step("ok",2);
            session.Policy.Grant(peer, BrokerPermission.Status);
            await Step("ok",2);
            await Step("denied",2);
            await OwnMeasurement(4);
            session.Policy.Revoke(peer);
            await Step("denied",4);
            await Step("denied",4);
            session.Policy.Grant(peer, BrokerPermission.Measure);
            await Step("denied",4);
            await Step("ok",7);
            await client.WaitForExitAsync(ct);
            if (client.ExitCode != 0) throw new Exception("Test client exit");
            await OwnMeasurement(8);
            try
            {
                session.Policy.Capture(peer, BrokerPermission.Measure, session.Generation);
                throw new Exception("Exited client retained access");
            }
            catch (ModuleError e) when (e.Message == "access_denied") { }
            Console.WriteLine("PASS child client reconnect, 4 denials, display=2,4,7,8, exit and removal");
        }
        finally
        {
            lifetime.Cancel();
            if (started && !client.HasExited)
            {
                client.StandardInput.Close();
                await client.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(10));
            }
            try { await listener; }
            catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { }
        }

        async Task OwnMeasurement(int value)
        {
            var request = new Request(1, endpoint.Instance, session.Generation, Guid.NewGuid(),
                Environment.ProcessId, "measure", new(value,1), 2000);
            await BrokerClient.CallAsync(endpoint, request, ct);
            if (display.Last != value) throw new Exception("Independent caller affected");
        }
    }
}
