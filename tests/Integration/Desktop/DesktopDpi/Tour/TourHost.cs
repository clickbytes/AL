using AL.Desktop;
using AL.Session.Contracts;
using AL.Session.Transport;
using Avalonia.Controls;

/// <summary>What the connected host of the tour answers. No reading changes, so that no picture depends on time.</summary>
/// <param name="agent">The terminal that started with the limits of an account.</param>
internal sealed class TourHost(SessionInfo[] sessions, Guid agent) : IDisposable
{
    private readonly SubstituteHost host = new((request, reply, _) => Task.FromResult(request.Op switch
    {
        "list" => reply with { Sessions = sessions },
        "resources" => reply with
        {
            Resources = TerminalResourceSnapshot.Unsupported with
            {
                Origin = request.Session == agent ? LimitOrigin.Agent : LimitOrigin.None
            }
        },
        "domains" => reply with
        {
            RootSlotLimit = 8, RootReservedSlots = 2, Domains = [new("default", 4, 2, 4)]
        },
        "agent.sessions" => reply with { Profiles = [] },
        "terminal.programs" => reply with { Programs = [] },
        "terminal.end" => reply with { End = new(null) },
        // A program runs, so that closing the pane asks.
        "terminal.idle" => reply with { Idle = new(false) },
        _ => reply
    }), TimeSpan.FromSeconds(60));

    internal Connection Connect(Window window)
    {
        var connecting = host.ConnectAsync(CancellationToken.None);
        TourCapture.Until(window, () => connecting.IsCompleted, "The substitute host did not answer.");
        return connecting.GetAwaiter().GetResult();
    }

    public void Dispose() => host.Dispose();
}
