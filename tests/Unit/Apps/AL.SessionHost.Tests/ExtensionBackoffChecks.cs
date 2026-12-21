using AL.Extensions;
using AL.Session.Contracts;
using AL.SessionHost;
using AL.Session.Transport;

internal static class ExtensionBackoffChecks
{
    internal static async Task RunAsync()
    {
        var clock = new ManualClock();
        var client = new ExtensionWorkerScope(Guid.NewGuid(), PerSession: false);
        var other = new ExtensionWorkerScope(Guid.NewGuid(), PerSession: false);
        var policy = new ExtensionRestartBackoff(clock);
        foreach (var delay in new[] { 250, 500, 1000, 2000, 2000 })
        {
            var start = clock.GetTimestamp();
            policy.RecordFailure(client, start, start);
            Check(policy.IsBlocked(client) && !policy.IsBlocked(other), "worker backoff is client-local");
            clock.Advance(delay - 1);
            Check(policy.IsBlocked(client), $"expected {delay}ms cooldown");
            clock.Advance(1);
            Check(!policy.IsBlocked(client), "cooldown opens exactly at its deadline");
        }

        var healthy = clock.GetTimestamp();
        clock.Advance(30_000);
        policy.RecordFailure(client, healthy, clock.GetTimestamp());
        clock.Advance(249);
        Check(policy.IsBlocked(client), "healthy worker restarts at initial cooldown");
        clock.Advance(1);
        Check(!policy.IsBlocked(client), "healthy run clears the prior failure streak");
        policy.RecordFailure(client, clock.GetTimestamp(), clock.GetTimestamp());
        policy.Clear(client);
        Check(!policy.IsBlocked(client), "client cleanup clears cooldown immediately");
        policy.RecordFailure(client, clock.GetTimestamp(), clock.GetTimestamp());
        clock.Advance(250);
        Check(!policy.IsBlocked(client), "cleared cooldown restarts at initial delay");

        await CheckDeniedAsync(clock, client.Id);
        Console.WriteLine("PASS extension restart backoff bounds, isolation, healthy reset, cleanup, and denied activation");
    }

    private static async Task CheckDeniedAsync(TimeProvider clock, Guid client)
    {
        var directory = Directory.CreateTempSubdirectory("al-ext-backoff-");
        try
        {
            File.WriteAllText(Path.Combine(directory.FullName, "manifest.json"), """
                {
                  "manifestVersion":1,"id":"fixture.worker","name":"Fixture","version":"0.1.0","hostApi":">=1.0 <2.0",
                  "protocol":{"major":1,"minimumMinor":0,"maximumMinor":0},"entrypoints":{"win-x64":"Fixture.exe"},
                  "placement":{"preferred":"shared-worker","activation":"on-demand","stateless":true},
                  "capabilities":[{"id":"fixture.read","kind":"query","operation":"fixture.read@1","permission":"fixture.read"}],
                  "requestedPermissions":["fixture.read"],"dependencies":[],
                  "limits":{"cpuBasisPoints":100,"memoryBytes":67108864,"processes":1}
                }
                """);
            File.WriteAllText(Path.Combine(directory.FullName, "Fixture.exe"), "Never launched by this denial test.");
            var package = ExtensionPackage.Read(directory.FullName);
            var request = new ExtensionControl(package.Root, package.ManifestSha256, package.ExecutableSha256, []);
            var worker = new ExtensionWorkers(clock);
            var generation = Guid.NewGuid();
            async Task<string?> SendAsync(ExtensionControl control)
            {
                var id = Guid.NewGuid();
                return (await worker.HandleAsync(new Request("extensions.start", id, generation, client, Extension: control),
                    new Reply(id, generation, client), default)).Error;
            }

            for (var attempt = 0; attempt < 2; attempt++)
                Check(await SendAsync(request) == "extension_permission_denied", "permission denial never penalizes retry");
            var extraGrant = request with { Permissions = ["fixture.read", "fixture.extra"] };
            var duplicateGrant = request with { Permissions = ["fixture.read", "fixture.read"] };
            Check(await SendAsync(extraGrant) == "extension_permission_denied", "extra permission never starts worker");
            Check(await SendAsync(duplicateGrant) == "extension_permission_denied", "duplicate permission never starts worker");
            var changedHash = (request.ExecutableSha256![0] == '0' ? "1" : "0") + request.ExecutableSha256[1..];
            for (var attempt = 0; attempt < 2; attempt++)
                Check(await SendAsync(request with { ExecutableSha256 = changedHash }) == "extension_changed",
                    "identity rejection never penalizes retry");
            var changedManifest = (request.ManifestSha256![0] == '0' ? "1" : "0") + request.ManifestSha256[1..];
            Check(await SendAsync(request with { ManifestSha256 = changedManifest }) == "extension_changed",
                "manifest rejection never starts worker");
            await worker.DisconnectAsync(client);
            Check(await SendAsync(request) == "extension_permission_denied", "disconnect leaves no restart state");
        }
        finally { directory.Delete(recursive: true); }
    }

    private static void Check(bool success, string context)
    {
        if (!success) throw new InvalidOperationException(context);
    }

    private sealed class ManualClock : TimeProvider
    {
        private long ticks;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => ticks;
        internal void Advance(int milliseconds) => ticks += TimeSpan.FromMilliseconds(milliseconds).Ticks;
    }
}
