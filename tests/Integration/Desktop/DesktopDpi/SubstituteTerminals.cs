using System.Collections.Concurrent;
using AL.Session.Contracts;
using AL.Session.Transport;

/// <summary>
/// The terminals of the substitute host: one writer lease each, whether a program runs in them, and what was asked.
/// </summary>
internal sealed class SubstituteTerminals
{
    /// <summary>The writer of a terminal that another window controls.</summary>
    private static readonly Guid AnotherWindow = Guid.NewGuid();

    private sealed class Terminal
    {
        internal required SessionInfo Info { get; init; }
        internal bool? Idle;
        internal Guid Writer;
        internal long Epoch = 1;
        internal bool Ended;
        /// <summary>None when the host ended the terminal.</summary>
        internal int? ExitCode;
        internal bool MissedInList { get; set; }
    }

    private readonly ConcurrentDictionary<Guid, Terminal> terminals = new();
    private readonly List<Guid> order = [];
    private int processes = 15000;

    /// <summary>Every operation on a terminal, in the order it arrived.</summary>
    internal ConcurrentQueue<(string Op, Guid Session)> Asked { get; } = new();
    /// <summary>How long the host takes to say whether a terminal is idle.</summary>
    internal TimeSpan IdleDelay { get; set; }
    /// <summary>The host refuses to say whether a terminal is idle.</summary>
    internal bool RefuseIdle { get; set; }
    /// <summary>A program starts between the answer that a terminal is idle and the request to end it.</summary>
    internal bool StartsProgramAfterAnswer { get; set; }
    /// <summary>The reply to an end comes this much after the terminal ended, so that a read sees the end first.</summary>
    internal TimeSpan CloseReplyDelay { get; set; }
    /// <summary>The list is this slow once a terminal ended, so that the exit is handled before the close finishes.</summary>
    internal TimeSpan ListDelayAfterEnd { get; set; }
    /// <summary>The host does not say whether a terminal is idle before this has ended.</summary>
    internal Task IdleAnswered { get; set; } = Task.CompletedTask;
    /// <summary>A terminal that exited is still read as running until it was missing from a list.</summary>
    internal bool ListTellsFirst { get; set; }
    /// <summary>The connection drops instead of the reply to an end.</summary>
    internal bool DropsOnEnd { get; set; }
    /// <summary>The host fails to end these.</summary>
    internal HashSet<Guid> Stuck { get; } = [];
    /// <summary>The host refuses every new terminal.</summary>
    internal bool AtSessionLimit { get; set; }

    internal SessionInfo Add(bool? idle)
    {
        var info = new SessionInfo(Guid.NewGuid(), "cmd", Interlocked.Increment(ref processes), 1, 1, false, false);
        terminals[info.Id] = new() { Info = info, Idle = idle };
        order.Add(info.Id);
        return info;
    }

    internal bool Running(Guid id) => !terminals[id].Ended;
    internal bool HasWriter(Guid id) => terminals[id].Writer != default;
    internal long Epoch(Guid id) => terminals[id].Epoch;
    /// <summary>The program of the terminal exits by itself.</summary>
    internal void Exit(Guid id, int code = 0)
    {
        terminals[id].ExitCode = code;
        terminals[id].Ended = true;
    }
    internal void GiveToAnotherWindow(Guid id) => Move(terminals[id], AnotherWindow);
    /// <summary>The window that controlled the terminal is gone.</summary>
    internal void ReleaseWriter(Guid id) => Move(terminals[id], default);
    /// <summary>Frees what the connection of the client held.</summary>
    internal void ReleaseWritersOf(Guid client)
    {
        foreach (var terminal in terminals.Values.Where(terminal => terminal.Writer == client)) Move(terminal, default);
    }
    internal bool AskedToEnd(Guid id) => Asked.Any(call => call.Session == id && call.Op.StartsWith("close", StringComparison.Ordinal));

    private static void Move(Terminal terminal, Guid writer)
    {
        terminal.Writer = writer;
        terminal.Epoch++;
    }

    private static SessionInfo View(Terminal terminal, Guid client) =>
        terminal.Info with { Epoch = terminal.Epoch, CanWrite = terminal.Writer == client };

    internal async Task<Reply?> AnswerAsync(Request request, Reply reply)
    {
        switch (request.Op)
        {
            case "create" when AtSessionLimit:
                return reply with { Error = SessionErrorCodes.SessionLimit };
            case "list":
                if (ListDelayAfterEnd > TimeSpan.Zero && terminals.Values.Any(terminal => terminal.Ended))
                    await Task.Delay(ListDelayAfterEnd);
                foreach (var gone in terminals.Values.Where(terminal => terminal.Ended)) gone.MissedInList = true;
                return reply with
                {
                    Sessions = order.Select(id => terminals[id]).Where(terminal => !terminal.Ended)
                        .Select(terminal => View(terminal, request.Client)).ToArray()
                };
            case "terminal.programs": return reply with { Programs = [] };
            case "agent.sessions": return reply with { Profiles = [] };
        }
        if (!terminals.TryGetValue(request.Session, out var live)) return null;
        if (request.Op == "terminal.end")
            return reply with
            {
                End = new(live.Ended
                    ? new SessionEnd(request.Session, live.Info.Shell,
                        live.ExitCode is null ? SessionEndReason.Closed : SessionEndReason.Exited, live.ExitCode, 60_000, null)
                    : null)
            };
        if (request.Op != "read") Asked.Enqueue((request.Op, request.Session));
        if (live.Ended && !(request.Op == "read" && ListTellsFirst && !live.MissedInList))
            return reply with { Error = SessionErrorCodes.SessionMissing };
        switch (request.Op)
        {
            case "attach": break;
            case "claim":
                if (request.Epoch != live.Epoch) return reply with { Error = SessionErrorCodes.StaleEpoch };
                if (live.Writer == default) Move(live, request.Client);
                break;
            case "detach":
                if (live.Writer == request.Client) Move(live, default);
                return reply;
            case "resize" or "write": return reply;
            case "read":
                await Task.Delay(20);
                return reply with
                {
                    Info = View(live, request.Client), Signals = TerminalSignals.None,
                    Frame = new TerminalFrame(0, 80, 24, 0, 0, true, false, false, [], [])
                };
            case "terminal.idle":
                await Task.Delay(IdleDelay);
                await IdleAnswered;
                if (RefuseIdle) return reply with { Error = SessionErrorCodes.UnknownOp };
                var answer = new SessionIdle(live.Idle);
                if (StartsProgramAfterAnswer) live.Idle = false;
                return reply with { Idle = answer };
            case "close" or "close.idle":
                if (live.Writer != request.Client) return reply with { Error = SessionErrorCodes.Observer };
                if (request.Op == "close.idle" && live.Idle != true) return reply with { Error = SessionErrorCodes.SessionBusy };
                if (DropsOnEnd) throw new IOException("injected");
                if (Stuck.Contains(request.Session)) return reply with { Error = SessionErrorCodes.HostFailure };
                live.Ended = true;
                await Task.Delay(CloseReplyDelay);
                return reply;
            default: return null;
        }
        return reply with { Info = View(live, request.Client) };
    }
}
