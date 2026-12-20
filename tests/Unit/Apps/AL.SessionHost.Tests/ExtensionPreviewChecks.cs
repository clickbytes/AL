using AL.Session.Contracts;
using AL.Session.Transport;
using AL.SessionHost;
using AL.SessionHost.Tests;

internal static class ExtensionPreviewChecks
{
    internal static async Task RunAsync()
    {
        var saved = Environment.GetEnvironmentVariable(PreviewFeatures.ExtensionsEnvironmentVariable);
        try
        {
            foreach (var value in new string?[] { null, "true", "0", " 1" })
            {
                Environment.SetEnvironmentVariable(PreviewFeatures.ExtensionsEnvironmentVariable, value);
                if (PreviewFeatures.ExtensionsEnabled) throw new Exception("Extensions unexpectedly enabled.");
            }
            Environment.SetEnvironmentVariable(PreviewFeatures.ExtensionsEnvironmentVariable, null);
            await CheckDisabledAsync();
            Environment.SetEnvironmentVariable(PreviewFeatures.ExtensionsEnvironmentVariable, "1");
            await ExtensionBackoffChecks.RunAsync();
            await ExtensionPlacementChecks.RunAsync();
            await ExtensionProviderChecks.RunAsync();
        }
        finally { Environment.SetEnvironmentVariable(PreviewFeatures.ExtensionsEnvironmentVariable, saved); }
    }

    private static async Task CheckDisabledAsync()
    {
        var directory = new SessionDirectory(new FakeProvider());
        var client = Guid.NewGuid();
        var generation = Guid.NewGuid();
        Request New(string op) => new(op, Guid.NewGuid(), generation, client);
        Task<Reply> Send(Request request) =>
            directory.HandleAsync(request, new Reply(request.RequestId, generation, client), false, CancellationToken.None);
        var grant = new ExtensionControl(@"C:\fixture", new string('A', 64), new string('B', 64), []);
        var calls = new[] {
            New("extensions.providers"), New("extensions.capabilities"), New("extensions.start") with { Extension = grant },
            New("extensions.call") with { Extension = new(Generation: Guid.NewGuid(), CapabilityId: "fixture.status", Payload: []) },
            New("create.extension") with { Columns = 80, Rows = 24, Extension = grant with { CapabilityId = "fixture.pty" } }
        };
        foreach (var call in calls)
            if ((await Send(call)).Error != SessionErrorCodes.ExtensionsDisabled)
                throw new Exception($"Disabled extension operation did not refuse {call.Op}");
        if ((await Send(New("domains"))).RootReservedSlots != 0 || !directory.Empty)
            throw new Exception("Disabled provider consumed a reservation or created a session");
        if ((await Send(New("extensions.stop") with { Extension = new(Generation: Guid.NewGuid()) })).Error
            == SessionErrorCodes.ExtensionsDisabled)
            throw new Exception("Disabled features blocked cleanup");
    }
}
