using AL.Extensions;
using AL.Session.Contracts;
using AL.SessionHost;
using AL.SessionHost.Tests;
using AL.Session.Transport;

internal static class ExtensionProviderChecks
{
    internal static async Task RunAsync()
    {
        var folder = Directory.CreateTempSubdirectory("al-provider-checks-");
        try { await RunAsync(folder.FullName); }
        finally { folder.Delete(recursive: true); }
    }

    private static async Task RunAsync(string folder)
    {
        const string capability = "fixture.pty";
        const string consent = "fixture.start";
        File.WriteAllText(Path.Combine(folder, "manifest.json"), """
            {
              "manifestVersion":1,"id":"fixture.worker","name":"Fixture","version":"0.1.0","hostApi":">=1.0 <2.0",
              "protocol":{"major":1,"minimumMinor":0,"maximumMinor":0},"entrypoints":{"win-x64":"Fixture.exe"},
              "placement":{"preferred":"per-session","activation":"on-demand","stateless":true},
              "capabilities":[{"id":"fixture.pty","kind":"session-provider","permission":"fixture.start"},
                              {"id":"fixture.ungranted","kind":"session-provider"},
                              {"id":"fixture.query","kind":"query","operation":"fixture.status@1"}],
              "requestedPermissions":["fixture.start"],"dependencies":[],
              "limits":{"cpuBasisPoints":100,"memoryBytes":67108864,"processes":1}
            }
            """);
        File.WriteAllText(Path.Combine(folder, "Fixture.exe"), "Never executed by the fake terminal backend.");
        var pkg = ExtensionPackage.Read(folder);
        var approved = new ExtensionControl(pkg.Root, pkg.ManifestSha256, pkg.ExecutableSha256, [consent], CapabilityId: capability);
        var backend = new FakeExtension();
        var sessions = new SessionDirectory(new FakeProvider(), backend);
        var client = Guid.NewGuid();
        var generation = Guid.NewGuid();
        Request New(string operation) => new(operation, Guid.NewGuid(), generation, client);
        var create = New("create.extension") with { Columns = 91, Rows = 27, Domain = "background", Extension = approved };
        Task<Reply> Send(Request request, SessionDirectory? target = null, CancellationToken token = default) =>
            (target ?? sessions).HandleAsync(request, new Reply(request.RequestId, generation, client), false, token);
        async Task EmptyAsync()
        {
            var limits = await Send(New("domains"));
            Require(limits.RootReservedSlots == 0 && limits.Domains!.All(domain => domain.ReservedSlots == 0) &&
                (await Send(New("list"))).Sessions!.Length == 0, "no slot or session leaked");
        }

        var enabled = Environment.GetEnvironmentVariable(PreviewFeatures.ExtensionsEnvironmentVariable);
        try
        {
            Environment.SetEnvironmentVariable(PreviewFeatures.ExtensionsEnvironmentVariable, null);
            Require((await Send(create)).Error == SessionErrorCodes.ExtensionsDisabled &&
                backend.Calls == 0, "opt-out takes precedence over a valid saved provider grant");
            await EmptyAsync();
        }
        finally { Environment.SetEnvironmentVariable(PreviewFeatures.ExtensionsEnvironmentVariable, enabled); }

        var noBackend = new SessionDirectory(new FakeProvider());
        Require((await Send(New("extensions.providers"), noBackend)).Error == "extension_provider_unavailable" &&
            (await Send(create, noBackend)).Error == "extension_provider_unavailable", "optional backend unavailable");
        Require((await Send(New("extensions.providers"))).Extension?.Version == 1, "provider advertisement");
        Require((await Send(New("extensions.capabilities"))).Extension?.Version == 1, "worker advertisement unchanged");
        var wrongHash = (pkg.ExecutableSha256[0] == '0' ? "1" : "0") + pkg.ExecutableSha256[1..];
        var wrongManifest = (pkg.ManifestSha256[0] == '0' ? "1" : "0") + pkg.ManifestSha256[1..];
        (Request Request, string Error)[] rejected =
        [
            (create with { Domain = "unknown" }, "invalid_domain"),
            (create with { Columns = 0 }, "invalid_size"),
            (create with { Session = Guid.NewGuid(), Epoch = 1 }, "invalid_extension_request"),
            (create with { Text = "unexpected" }, "invalid_extension_request"),
            (create with { Extension = approved with { Payload = [] } }, "invalid_extension_request"),
            (New("list") with { Extension = approved }, "unexpected_extension"),
            (create with { Extension = approved with { CapabilityId = "fixture.query" } }, "extension_provider_denied"),
            (create with { Extension = approved with { CapabilityId = "fixture.ungranted" } }, "extension_permission_denied"),
            (create with { Extension = approved with { Permissions = [] } }, "extension_permission_denied"),
            (create with { Extension = approved with { Permissions = [consent, "fixture.extra"] } }, "extension_permission_denied"),
            (create with { Extension = approved with { Permissions = [consent, consent] } }, "extension_permission_denied"),
            (create with { Extension = approved with { ExecutableSha256 = wrongHash } }, "extension_changed"),
            (create with { Extension = approved with { ManifestSha256 = wrongManifest } }, "extension_changed"),
        ];
        foreach (var item in rejected)
        {
            Require((await Send(item.Request)).Error == item.Error, $"expected {item.Error}");
            await EmptyAsync();
        }
        Require(backend.Calls == 0, "rejected requests do not start a provider");

        backend.Fail = true;
        Require((await Send(create)).Error == "extension_provider_unavailable", "backend failure reported safely");
        await EmptyAsync();
        backend.Fail = false;
        using (var cancellation = new CancellationTokenSource())
        {
            backend.OnStart = cancellation.Cancel;
            try
            {
                await Send(create, token: cancellation.Token);
                throw new InvalidOperationException("Expected provider cancellation.");
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
            Require(backend.Last?.Disposals == 1, "unpublished cancelled terminal disposed");
            await EmptyAsync();
        }
        backend.OnStart = null;
        var started = await Send(create);
        Require(started.Info is { Shell: capability, CanWrite: true, Epoch: 1 }, "provider creates normal owned session");
        Require(backend.LastRequest == (pkg.Registration.ExecutablePath, capability, pkg.Root, 100, 67108864L, 1, 91, 27) &&
            backend.GuardHeld, "backend gets approved identity, working directory, size, and manifest limits under guard");
        var domain = (await Send(New("domains"))).Domains!.Single(value => value.Id == "background");
        Require(domain.ReservedSlots == 1, "successful provider uses one requested domain slot");
        var session = started.Info!;
        Require((await Send(New("close") with { Session = session.Id, Epoch = session.Epoch })).Error is null &&
            backend.Last?.Disposals == 1, "provider uses owned-session cleanup");
        await EmptyAsync();
        Console.WriteLine("PASS external session provider authorization, protected launch arguments, admission rollback and cleanup");
    }

    private static void Require(bool success, string reason)
    {
        if (!success) throw new InvalidOperationException(reason);
    }

    private sealed class FakeExtension : IExtensionTerminalProvider
    {
        internal int Calls { get; private set; }
        internal bool Fail { get; set; }
        internal bool GuardHeld { get; private set; }
        internal Action? OnStart { get; set; }
        internal FakeTerminal? Last { get; private set; }
        internal (string Executable, string Capability, string Directory, int Cpu, long Memory, int Processes, int Columns, int Rows)
            LastRequest { get; private set; }

        public Task<ITerminalSession> StartExtensionSessionAsync(string executable, string capabilityId, string workingDirectory,
            int cpuBasisPoints, long memoryBytes, int processes, int columns, int rows, CancellationToken ct)
        {
            Calls++;
            LastRequest = (executable, capabilityId, workingDirectory, cpuBasisPoints, memoryBytes, processes, columns, rows);
            try { using var file = File.Open(executable, FileMode.Open, FileAccess.Write, FileShare.Read); }
            catch (IOException) { GuardHeld = true; }
            if (Fail) throw new IOException("injected provider failure");
            OnStart?.Invoke();
            return Task.FromResult<ITerminalSession>(Last = new FakeTerminal(4000 + Calls));
        }
    }
}
