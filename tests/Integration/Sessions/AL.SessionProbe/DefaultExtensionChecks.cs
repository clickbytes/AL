using AL.Extensions;
using AL.Session.Client;
using AL.Session.Contracts;

namespace AL.SessionProbe;

internal static class DefaultExtensionChecks
{
    internal static async Task RunAsync(CancellationToken ct)
    {
        if (Environment.GetEnvironmentVariable(PreviewFeatures.ExtensionsEnvironmentVariable) is not null)
            throw new InvalidOperationException("Default-mode probe requires an unset feature flag.");
        await using var client = await SessionClient.OpenAsync(ct);
        if (await client.SupportsExtensionsAsync(ct) || await client.SupportsExtensionProvidersAsync(ct))
            throw new InvalidOperationException("Default host advertised experimental extensions.");
        var terminal = await client.CreateAsync("cmd", 80, 24, ct);
        try
        {
            var before = await client.ReadDomainsAsync(ct);
            await ExpectAsync(() => client.StartExtensionAsync(Request("fixture"), ct),
                SessionErrorCodes.ExtensionsDisabled);
            await ExpectAsync(() => client.StartSessionExtensionAsync(terminal.Id, terminal.Epoch, Request("fixture-session"), ct),
                SessionErrorCodes.ExtensionsDisabled);
            await ExpectAsync(() => client.CreateExtensionSessionAsync(Request("fixture-provider", "fixture.terminal"), 80, 24, ct),
                SessionErrorCodes.ExtensionProviderUnavailable);
            var after = await client.ReadDomainsAsync(ct);
            var remaining = (await client.ListAsync(ct)).Single();
            if (before.RootReservedSlots != after.RootReservedSlots || remaining.Id != terminal.Id ||
                remaining.ProcessId != terminal.ProcessId)
                throw new InvalidOperationException("Default-off requests changed running terminals or reservations.");
        }
        finally { await client.CloseAsync(terminal.Id, terminal.Epoch, ct); }
        Console.WriteLine("PASS default host hides extensions and refuses valid shared, per-session and provider requests; reservations unchanged");
    }

    private static ExtensionControl Request(string fixture, string? capability = null)
    {
        var package = ExtensionPackage.Read(Path.Combine(AppContext.BaseDirectory, "extensions", fixture));
        return new(package.Root, package.ManifestSha256, package.ExecutableSha256,
            package.Registration.RequestedPermissions.ToArray(), CapabilityId: capability);
    }

    private static async Task ExpectAsync(Func<Task> operation, string refusal)
    {
        try { await operation(); }
        catch (InvalidOperationException failure) when (failure.Message == refusal) { return; }
        throw new InvalidOperationException("Expected " + refusal);
    }
}
