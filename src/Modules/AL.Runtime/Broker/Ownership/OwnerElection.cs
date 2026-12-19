using Modules;
using System.Runtime.Versioning;

namespace AL.Runtime.Broker;

internal enum OwnerPresence { Absent, Registered, Unknown }
internal enum ConnectionAction { Start, Wait, Busy, Unavailable, Unverified }

internal static class OwnerElection
{
    // The marker is only a hint for choosing whether to start. Peer validation
    // and request correlation are still mandatory on every actual connection.
    [SupportedOSPlatform("windows")]
    private static string Name(Endpoint endpoint) => @"Local\" + endpoint.Name;

    [SupportedOSPlatform("windows")]
    internal static Mutex? TryRegister(Endpoint endpoint)
    {
        var handle = new Mutex(false, Name(endpoint), out bool first);
        if (first) return handle;
        handle.Dispose();
        return null;
    }

    [SupportedOSPlatform("windows")]
    internal static OwnerPresence Inspect(Endpoint endpoint)
    {
        try
        {
            if (!Mutex.TryOpenExisting(Name(endpoint), out var handle)) return OwnerPresence.Absent;
            handle.Dispose();
            return OwnerPresence.Registered;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or WaitHandleCannotBeOpenedException)
        {
            return OwnerPresence.Unknown;
        }
    }

    internal static ConnectionAction Decide(OwnerPresence presence, bool mayStart) =>
        (presence, mayStart) switch
        {
            (OwnerPresence.Registered, true) => ConnectionAction.Wait,
            (OwnerPresence.Registered, false) => ConnectionAction.Busy,
            (OwnerPresence.Absent, true) => ConnectionAction.Start,
            (OwnerPresence.Absent, false) => ConnectionAction.Unavailable,
            _ => ConnectionAction.Unverified
        };

    internal static ModuleError Failure(ConnectionAction action) => new(action switch
    {
        ConnectionAction.Busy => "owner_busy",
        ConnectionAction.Unavailable => "owner_unavailable",
        ConnectionAction.Unverified => "owner_unverified",
        _ => throw new ArgumentOutOfRangeException(nameof(action))
    });
}
