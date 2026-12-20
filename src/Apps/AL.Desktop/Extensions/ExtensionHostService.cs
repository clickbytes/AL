using AL.Extensions;
using AL.Session.Client;
using AL.Session.Contracts;

namespace AL.Desktop;

internal sealed class ExtensionHostService : IAsyncDisposable
{
    private readonly SemaphoreSlim operations = new(1, 1);
    private SessionClient? client;
    private SessionExtensionBinding? binding;
    private Guid? generation;
    private bool disposed;

    internal static ExtensionPackage Register(string root)
    {
        RequireEnabled();
        return ExtensionPackage.Read(root);
    }

    internal static void RequireEnabled()
    {
        if (!PreviewFeatures.ExtensionsEnabled)
            throw new InvalidOperationException(SessionFailure.Describe(SessionErrorCodes.ExtensionsDisabled));
    }
    internal bool Active => generation.HasValue;
    internal int? ProcessId { get; private set; }
    internal SessionExtensionBinding? SessionBinding => binding;
    internal bool CanInvoke => PreviewFeatures.ExtensionsEnabled && Active && (binding is null || binding.IsCurrent);

    internal static ExtensionControl Approve(ExtensionPackage package, IReadOnlySet<string> permissions, string? provider = null)
    {
        var declared = package.Registration.RequestedPermissions.ToHashSet(StringComparer.Ordinal);
        if (!declared.SetEquals(permissions))
            throw new InvalidOperationException("Approve the declared permissions before starting.");
        if (provider is not null)
        {
            var capability = package.Registration.Capabilities.SingleOrDefault(item =>
                item.Kind == ExtensionCapabilityKind.SessionProvider && item.Id == provider);
            if (capability is null) throw new InvalidOperationException("Select a declared session provider.");
            if (capability.Permission is not { } permission || !declared.Contains(permission))
                throw new InvalidOperationException("The selected provider lacks its required manifest permission.");
        }
        return new(package.Root, package.ManifestSha256, package.ExecutableSha256, permissions.ToArray(),
            CapabilityId: provider);
    }

    internal async Task StartAsync(ExtensionPackage package, IReadOnlySet<string> permissions,
        SessionExtensionBinding? target, CancellationToken ct)
    {
        RequireEnabled();
        await operations.WaitAsync(ct);
        try
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            if (Active) throw new InvalidOperationException("Stop the current extension before starting another.");
            var request = Approve(package, permissions);
            ExtensionControlResult reply;
            if (package.Registration.Placement == ExtensionPlacementKind.PerSession)
            {
                if (target is null) throw new ExtensionTargetUnavailableException();
                reply = await target.Controller.RunExtensionAsync(target, foreground: true, async token =>
                {
                    if (!await target.Owner.SupportsExtensionsAsync(token))
                        throw new InvalidOperationException("This session host does not support external extensions.");
                    if (!target.IsCurrent) throw new ExtensionTargetUnavailableException();
                    return await target.Owner.StartSessionExtensionAsync(target.Target, request, token);
                }, ct);
            }
            else
            {
                client ??= await SessionClient.OpenAsync(ct);
                if (!await client.SupportsExtensionsAsync(ct))
                    throw new InvalidOperationException("This session host does not support external extensions.");
                reply = await client.StartExtensionAsync(request, ct);
                target = null;
            }
            if (reply.Generation is not { } running || running == Guid.Empty || reply.ProcessId is not > 0)
                throw new InvalidDataException("The session host did not report an active extension.");
            binding = target;
            generation = running;
            ProcessId = reply.ProcessId;
        }
        catch
        {
            if (!Active) await ResetAsync();
            throw;
        }
        finally { operations.Release(); }
    }

    internal async Task<byte[]> InvokeAsync(string capabilityId, byte[] payload, CancellationToken ct)
    {
        RequireEnabled();
        await operations.WaitAsync(ct);
        try
        {
            if (generation is not { } running)
                throw new InvalidOperationException("Start the extension first.");
            var reply = binding is { } target
                ? await target.Controller.RunExtensionAsync(target, foreground: true,
                    token => target.Owner.InvokeSessionExtensionAsync(target.Target, running, capabilityId, payload, token), ct)
                : await client!.InvokeExtensionAsync(running, capabilityId, payload, ct);
            if (reply.Generation != running || reply.Payload is null)
                throw new InvalidDataException("Invalid extension result.");
            return reply.Payload;
        }
        catch (InvalidOperationException failure) when (failure.Message is SessionErrorCodes.ExtensionCapabilityDenied or SessionErrorCodes.ExtensionRejected)
        {
            throw;
        }
        catch (Exception failure)
        {
            if (binding is null || WorkerGone(failure)) await ResetAsync();
            throw;
        }
        finally { operations.Release(); }
    }

    internal async Task StopAsync(CancellationToken ct)
    {
        await operations.WaitAsync(ct);
        try
        {
            if (generation is { } running)
            {
                if (binding is { } target)
                    await target.Controller.RunExtensionAsync(target, foreground: false,
                        token => target.Owner.StopSessionExtensionAsync(target.Target, running, token), ct);
                else if (client is not null)
                    await client.StopExtensionAsync(running, ct);
            }
            await ResetAsync();
        }
        catch (Exception failure)
        {
            if (binding is null || failure is ExtensionTargetUnavailableException || WorkerGone(failure))
                await ResetAsync();
            throw;
        }
        finally { operations.Release(); }
    }

    private static bool WorkerGone(Exception failure) => failure is InvalidOperationException
    {
        Message: SessionErrorCodes.ExtensionStale or SessionErrorCodes.ExtensionExited or SessionErrorCodes.ExtensionOutcomeUnknown or SessionErrorCodes.ExtensionDrainFailed
            or SessionErrorCodes.StaleEpoch or SessionErrorCodes.Observer or SessionErrorCodes.NotAttached or SessionErrorCodes.SessionClosed or SessionErrorCodes.SessionMissing or SessionErrorCodes.SessionExited
    };

    private async ValueTask ResetAsync()
    {
        var current = client;
        client = null;
        binding = null;
        generation = null;
        ProcessId = null;
        if (current is not null) await current.DisposeAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await operations.WaitAsync();
        try
        {
            disposed = true;
            await ResetAsync();
        }
        finally { operations.Release(); }
    }
}
