using AL.Extensions;
using AL.Session.Contracts;

namespace AL.Desktop;

internal sealed record ExtensionPresentation(string Metadata, bool Active, bool Faulted, bool WorkerLost,
    bool CanStart, bool CanInvoke, SessionExtensionBinding? Target);

internal sealed class ExtensionPresenter(ExtensionHostService host)
{
    private readonly List<ExtensionPackage> registered = [];
    private readonly HashSet<string> faultedIds = new(StringComparer.Ordinal);
    private ExtensionPackage? running;
    internal IReadOnlyList<ExtensionPackage> Packages => registered;
    internal PresentationPhase Phase { get; private set; } = PresentationPhase.Empty;
    internal bool Busy => Phase == PresentationPhase.Loading;

    internal async Task<string?> PerformAsync(Func<CancellationToken, Task> action, CancellationToken lifetime,
        Action update, bool bounded)
    {
        if (Busy || lifetime.IsCancellationRequested) return null;
        Phase = PresentationPhase.Loading;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime);
        if (bounded) timeout.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            update();
            await action(timeout.Token);
            timeout.Token.ThrowIfCancellationRequested();
            Phase = registered.Count == 0 ? PresentationPhase.Empty : PresentationPhase.Ready;
            return null;
        }
        catch (OperationCanceledException)
        {
            var expired = timeout.IsCancellationRequested && !lifetime.IsCancellationRequested;
            Phase = expired ? PresentationPhase.Error : PresentationPhase.Cancelled;
            return lifetime.IsCancellationRequested ? null : expired
                ? "The operation timed out. Check the worker and target before retrying. The outcome is unknown."
                : "The operation was interrupted. Check the target before retrying.";
        }
        catch (Exception failure)
        {
            Phase = PresentationPhase.Error;
            return failure.Message switch
            {
                SessionErrorCodes.ExtensionsDisabled =>
                    "This host has experimental extensions disabled. Start a separate test host and desktop with the same opt-in.",
                SessionErrorCodes.ExtensionChanged or SessionErrorCodes.ExtensionPermissionDenied =>
                    SessionFailure.Describe(failure.Message),
                _ => failure.Message
            };
        }
    }

    internal async Task RegisterAsync(string root, CancellationToken token)
    {
        var package = await Task.Run(() => ExtensionHostService.Register(root), token);
        token.ThrowIfCancellationRequested();
        if (registered.Any(old => old.Registration.Id == package.Registration.Id))
            throw new InvalidOperationException("An extension with this ID is already registered.");
        registered.Add(package);
    }

    // Approval belongs to this window's registration, even when two manifests are identical.
    private int IndexOf(ExtensionPackage package) => registered.FindIndex(item => ReferenceEquals(item, package));

    internal async Task StartAsync(ExtensionPackage package, IReadOnlySet<string> permissions,
        SessionExtensionBinding? target, CancellationToken token)
    {
        if (IndexOf(package) < 0 || host.Active)
            throw new InvalidOperationException("Select an available extension.");
        if (package.Registration.Placement == ExtensionPlacementKind.PerSession && target?.IsCurrent != true)
            throw new ExtensionTargetUnavailableException();
        try
        {
            await host.StartAsync(package, permissions, target, token);
            running = package;
            faultedIds.Remove(package.Registration.Id);
        }
        catch (InvalidOperationException failure) when (failure.Message == SessionErrorCodes.ExtensionRestartBackoff)
        {
            throw new InvalidOperationException("The worker is cooling down. Try starting it again shortly.", failure);
        }
        catch
        {
            faultedIds.Add(package.Registration.Id);
            throw;
        }
    }

    internal Task<byte[]> InvokeAsync(ExtensionPackage package, ExtensionCapability operation, CancellationToken token)
    {
        if (!ReferenceEquals(package, running) || !host.CanInvoke || operation.Operation is null ||
            operation.Kind is not (ExtensionCapabilityKind.Command or ExtensionCapabilityKind.Query) ||
            !package.Registration.Capabilities.Contains(operation))
            throw new InvalidOperationException("Select an available extension operation.");
        return host.InvokeAsync(operation.Id, "{}"u8.ToArray(), token);
    }

    internal async Task StopAsync(ExtensionPackage package, CancellationToken token)
    {
        if (!ReferenceEquals(package, running)) throw new InvalidOperationException("The active extension changed.");
        await host.StopAsync(token);
        running = null;
    }

    internal bool Remove(ExtensionPackage package)
    {
        var index = IndexOf(package);
        if (Busy || ReferenceEquals(package, running) || index < 0) return false;
        registered.RemoveAt(index);
        faultedIds.Remove(package.Registration.Id);
        Phase = registered.Count == 0 ? PresentationPhase.Empty : PresentationPhase.Ready;
        return true;
    }

    internal ExtensionPresentation Present(ExtensionPackage? selected, bool hasOperations, bool hasProviders,
        Func<SessionExtensionBinding?> capture)
    {
        var workerLost = false;
        if (!Busy && !host.Active && running is { } lost)
        {
            faultedIds.Add(lost.Registration.Id);
            running = null;
            workerLost = true;
            Phase = PresentationPhase.Error;
        }
        if (selected is null || IndexOf(selected) < 0)
            return new("Register a local package folder to inspect its manifest.", false, false, workerLost, false, false, null);
        var active = host.Active && ReferenceEquals(selected, running);
        var faulted = faultedIds.Contains(selected.Registration.Id);
        var perSession = selected.Registration.Placement == ExtensionPlacementKind.PerSession;
        var approvalTarget = perSession && !active ? capture() : null;
        var canStart = PreviewFeatures.ExtensionsEnabled && !Busy && !host.Active && hasOperations &&
            (!perSession || approvalTarget is not null);
        var info = selected.Registration;
        var targetUnavailable = active && !host.CanInvoke;
        var state = targetUnavailable ? "Approval needs review" :
            active ? $"Running · PID {host.ProcessId}" : faulted ? "Faulted" : "Dormant";
        var placement = !hasOperations && hasProviders ? "Placement · New screen" :
            PlacementDescription(perSession, active ? host.SessionBinding : approvalTarget, targetUnavailable);
        var metadata = $"{info.Name} {info.Version} · {state}\n{info.Id} · {info.RuntimeId}\n" +
            $"{placement}\n" +
            $"Executable: {info.ExecutablePath}\nSHA-256: {selected.ExecutableSha256}\n" +
            $"Requested limits: {info.RequestedLimits.CpuBasisPoints / 100.0:0.##}% CPU · " +
            $"{info.RequestedLimits.MemoryBytes:N0} bytes · {info.RequestedLimits.Processes} processes\n" +
            (info.Capabilities.Count == 0 ? "No commands or providers declared."
                : string.Join("\n", info.Capabilities.Select(item => $"{item.Id} · {item.Kind} {item.Operation}")));
        return new(metadata, active, faulted, workerLost, canStart, !Busy && active && !targetUnavailable, approvalTarget);
    }

    private static string PlacementDescription(bool perSession, SessionExtensionBinding? target, bool unavailable)
    {
        if (!perSession) return "Placement · Shared worker";
        if (target is null) return "Placement · Per terminal\nTake control of this terminal before approval.";
        var description = $"Placement · Per terminal\nTarget · {WorkspaceStyle.ProfileLabel(target.Shell)} · PID {target.ProcessId}";
        return unavailable ? description + "\nThe approved screen or control changed. Stop before approving another target." : description;
    }

}
