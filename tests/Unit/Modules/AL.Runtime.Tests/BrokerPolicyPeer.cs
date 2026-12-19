using AL.Runtime.Broker;
using Modules;
using System.Runtime.Versioning;

[SupportedOSPlatform("windows")]
internal static class BrokerPolicyPeer
{
    // Test helper. The parent writes a fixed sequence of steps, not commands.
    internal static async Task<int> Run(string instance, string generation)
    {
        var endpoint = new Endpoint(Guid.Parse(instance));
        var owner = Guid.Parse(generation);
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        int[] steps = [2,0,3,0,5,0,7];
        foreach (int value in steps)
        {
            if (await Console.In.ReadLineAsync(limit.Token) != "next") return 2;
            var query = new Request(1, endpoint.Instance, owner, Guid.NewGuid(), Environment.ProcessId,
                value == 0 ? "status" : "measure", value == 0 ? null : new(value,1), 2000);
            try
            {
                await BrokerClient.CallAsync(endpoint, query, limit.Token);
                Console.WriteLine("ok");
            }
            catch (ModuleError e) when (e.Message == "access_denied")
            {
                Console.WriteLine("denied");
            }
        }
        return 0;
    }
}
