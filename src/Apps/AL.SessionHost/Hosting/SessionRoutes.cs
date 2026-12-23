using AL.Session.Contracts;
using System.Collections.Frozen;
using AL.Session.Transport;
using global::Modules;

namespace AL.SessionHost;

// Immutable once composed. No client, domain or lease is cached between calls.
internal sealed class SessionRoutes
{
    internal readonly record struct Context(Request Request, Reply Reply, SessionDirectory? Directory,
        OwnedSession? Session, string? Domain)
    {
        internal OwnedSession.ControlHandler Control => new(Session!, Request.Client);
        internal SessionDirectory.CreationHandler Creation => new(Directory!, Request.Client);
    }

    internal sealed record Route(string Wire, string Id, int Version, bool RequiresSession, Type Contract, Type Response,
        Func<Context, CancellationToken, Task<Reply>> Invoke);

    private readonly FrozenDictionary<string, Route> routes;

    internal SessionRoutes(IEnumerable<Route> declarations)
    {
        var table = new Dictionary<string, Route>(StringComparer.Ordinal);
        HashSet<(string, int)> versions = [];
        HashSet<Type> contracts = [];
        foreach (var route in declarations)
        {
            if (string.IsNullOrWhiteSpace(route.Id) || route.Version != 1 || route.Invoke is null ||
                !versions.Add((route.Id, route.Version)) || !contracts.Add(route.Contract) ||
                !table.TryAdd(route.Wire, route))
                throw new InvalidOperationException($"Invalid session route: {route.Wire}");
        }
        if (table.Count != 20) throw new InvalidOperationException("Incomplete session control table.");
        routes = table.ToFrozenDictionary(StringComparer.Ordinal);
    }

    internal Task<Reply>? Dispatch(Context context, CancellationToken ct)
    {
        if (!routes.TryGetValue(context.Request.Op, out var route)) return null;
        if (route.RequiresSession != (context.Session is not null))
            return Task.FromResult(context.Reply with { Error = SessionErrorCodes.SessionMissing });
        return route.Invoke(context, ct);
    }

    internal static Route Bind<Q, T>(string wire, bool member, Func<Context, IHandler<Q, T>> handler,
        Func<Request, Q> decode, Func<Reply, T, Reply> encode) where Q : IRequest<T>
    {
        ArgumentNullException.ThrowIfNull(handler);
        return new(wire, "al.session." + wire, 1, member, typeof(Q), typeof(T), Invoke);

        async Task<Reply> Invoke(Context context, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                var response = await handler(context).HandleAsync(decode(context.Request), ct);
                return encode(context.Reply, response);
            }
            catch (ModuleError error) { return context.Reply with { Error = error.Message }; }
        }
    }
}
