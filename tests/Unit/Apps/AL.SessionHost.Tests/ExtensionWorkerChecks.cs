using System.Diagnostics;
using System.Globalization;
using AL.Extensions;
using AL.Session.Contracts;
using AL.Session.Transport;
using AL.SessionHost;
using AL.SessionHost.Tests;

internal static class ExtensionWorkerChecks
{
    private const int Places = 4;

    internal static async Task RunAsync()
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        var folder = Directory.CreateTempSubdirectory("al-ext-worker-");
        try
        {
            await RunAsync(folder.FullName, limit.Token);
        }
        catch
        {
            Console.WriteLine($"Extension worker fixture kept at {folder.FullName}");
            throw;
        }
        folder.Delete(recursive: true);
        Console.WriteLine("PASS a bad or missing handshake and an old generation are refused and free the worker's place");
    }

    private static async Task RunAsync(string root, CancellationToken ct)
    {
        var package = Package(root);
        var approved = new ExtensionControl(package.Root, package.ManifestSha256, package.ExecutableSha256, ["fixture.read"]);
        var workers = new ExtensionWorkers();

        Task<Reply> Send(string op, Guid client, ExtensionControl control)
        {
            var request = new Request(op, Guid.NewGuid(), Guid.NewGuid(), client, Extension: control);
            return workers.HandleAsync(request, new(request.RequestId, request.Generation, client), ct);
        }
        Task<Reply> Start(Guid client, string mode)
        {
            File.WriteAllText(Path.Combine(root, ExtensionWorkerStandIn.ModeFile), mode);
            File.Delete(Path.Combine(root, ExtensionWorkerStandIn.ProcessFile));
            return Send("extensions.start", client, approved);
        }
        Task<Reply> Call(Guid client, Guid generation) =>
            Send("extensions.call", client, new(Generation: generation, CapabilityId: "fixture.echo", Payload: [42]));
        Task<Reply> Stop(Guid client, Guid generation) => Send("extensions.stop", client, new(Generation: generation));

        var clients = new List<Guid>();
        try
        {
            // More failures than there are places, so a kept place shows in what follows.
            var client = Guid.NewGuid();
            clients.Add(client);
            foreach (var mode in new[] { "exit", "not-a-frame", "other-kind", "other-id", "other-version", "other-generation" })
            {
                var reply = await Start(client, mode);
                Check(reply.Error == SessionErrorCodes.ExtensionHandshakeFailed, $"{mode}: {reply.Error}");
                Check(Ended(root), $"{mode}: the worker is ended");
            }

            var watch = Stopwatch.StartNew();
            var silent = await Start(client, "silent").WaitAsync(TimeSpan.FromSeconds(30), ct);
            Check(silent.Error == SessionErrorCodes.ExtensionHandshakeTimeout, $"silent: {silent.Error}");
            Check(watch.Elapsed >= TimeSpan.FromSeconds(11.5), $"the worker had its time, not {watch.Elapsed}");
            Check(Ended(root), "silent: the worker is ended");

            var first = await Start(client, "good");
            Check(first.Extension is { Generation: not null }, $"a good worker starts: {first.Error}");
            var old = first.Extension!.Generation!.Value;
            Check((await Stop(client, old)).Error is null, "stop");
            var current = (await Start(client, "good")).Extension!.Generation!.Value;
            Check(current != old, "each start has its own generation");
            Check((await Call(client, old)).Error == SessionErrorCodes.ExtensionStale, "call with an old generation");
            Check((await Stop(client, old)).Error == SessionErrorCodes.ExtensionStale, "stop with an old generation");
            Check((await Call(client, current)).Extension?.Payload is [42], "the running worker is not affected");
            Check((await Stop(client, current)).Error is null, "stop");

            for (var i = 0; i <= Places; i++)
            {
                var other = Guid.NewGuid();
                var generation = (await Start(other, "old-result")).Extension!.Generation!.Value;
                Check((await Call(other, generation)).Error == SessionErrorCodes.ExtensionOutcomeUnknown,
                    "a result of another generation");
                Check(Ended(root) && (await Call(other, generation)).Error == SessionErrorCodes.ExtensionStale,
                    "that worker is retired");
            }

            var holders = new List<Guid>();
            for (var i = 0; i < Places; i++)
            {
                holders.Add(Guid.NewGuid());
                clients.Add(holders[^1]);
                var reply = await Start(holders[^1], "good");
                Check(reply.Error is null, $"place {i + 1} is free after the failures: {reply.Error}");
            }
            Check((await Start(Guid.NewGuid(), "good")).Error == SessionErrorCodes.ExtensionCapacity, "all places taken");
        }
        finally
        {
            foreach (var owner in clients) await workers.DisconnectAsync(owner);
        }
    }

    private static ExtensionPackage Package(string root)
    {
        foreach (var file in Directory.EnumerateFiles(AppContext.BaseDirectory))
            File.Copy(file, Path.Combine(root, Path.GetFileName(file)));
        File.Copy(Environment.ProcessPath!, Path.Combine(root, "Fixture.exe"));
        File.WriteAllText(Path.Combine(root, "manifest.json"), """
            {
              "manifestVersion":1,"id":"fixture.worker","name":"Fixture","version":"0.1.0","hostApi":">=1.0 <2.0",
              "protocol":{"major":1,"minimumMinor":0,"maximumMinor":0},"entrypoints":{"win-x64":"Fixture.exe"},
              "placement":{"preferred":"shared-worker","activation":"on-demand","stateless":true},
              "capabilities":[{"id":"fixture.echo","kind":"query","operation":"fixture.echo@1","permission":"fixture.read"}],
              "requestedPermissions":["fixture.read"],"dependencies":[],
              "limits":{"cpuBasisPoints":500,"memoryBytes":268435456,"processes":1}
            }
            """);
        return ExtensionPackage.Read(root);
    }

    private static bool Ended(string root)
    {
        var path = Path.Combine(root, ExtensionWorkerStandIn.ProcessFile);
        if (!File.Exists(path)) return false;
        try
        {
            using var worker = Process.GetProcessById(int.Parse(File.ReadAllText(path), CultureInfo.InvariantCulture));
            return worker.HasExited;
        }
        catch (ArgumentException) { return true; }
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
