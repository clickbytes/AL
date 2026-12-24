using AL.Session.Contracts;
using System.Collections.Concurrent;
using System.Diagnostics;
using AL.Session.Transport;

namespace AL.SessionHost;

internal sealed class ClientRegistry(SessionDirectory sessions)
{
    private sealed class Registration(Process process)
    {
        private readonly int pid = process.Id;
        private readonly long birth = process.StartTime.ToUniversalTime().Ticks;
        private readonly TaskCompletionSource paired = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private readonly CancellationTokenSource disconnect = new();
        internal CancellationToken Closed => disconnect.Token;
        internal Task Paired => paired.Task;

        internal bool Bind(Process peer) =>
            peer.Id == pid && peer.StartTime.ToUniversalTime().Ticks == birth &&
            !Closed.IsCancellationRequested && paired.TrySetResult();

        internal void End() => disconnect.Cancel();
        internal void OnExit(object? sender, EventArgs e) => End();
    }

    private readonly ConcurrentDictionary<Guid, Registration> clients = new();
    private readonly Guid generation = sessions.Events.Generation;
    // One place for each control connection. A data lane only joins a client that has one.
    private readonly SemaphoreSlim places = new(Limit, Limit);
    internal const int Limit = 64;

    internal async Task ServeAsync(Stream pipe, Process peer, bool data, CancellationToken stop)
    {
        using var start = CancellationTokenSource.CreateLinkedTokenSource(stop);
        start.CancelAfter(TimeSpan.FromSeconds(5));
        var request = await Wire.ReadRequestAsync(pipe, start.Token);
        if (peer.HasExited || request.RequestId == default || request.Version != 1 || request.Sequence != 1)
            return;

        if (data)
        {
            if (request != new Request("bind", request.RequestId, generation, request.Client, Sequence: 1) ||
                !clients.TryGetValue(request.Client, out var registration) || !registration.Bind(peer))
                return;
            try
            {
                await Wire.SendAsync(pipe, new Reply(request.RequestId, generation, request.Client), start.Token);
                await ExchangeAsync(pipe, peer, true, request.Client, registration.Closed);
            }
            finally { registration.End(); }
            return;
        }

        if (request != new Request("hello", request.RequestId, default, default, Sequence: 1)) return;
        if (!places.Wait(0))
        {
            // A client rejects a reply without a generation and an ID, also a refusal.
            await Wire.SendAsync(pipe,
                new Reply(request.RequestId, generation, Guid.NewGuid(), SessionErrorCodes.HostBusy), start.Token);
            return;
        }
        try { await ServeClientAsync(pipe, peer, request.RequestId, start.Token, stop); }
        finally { places.Release(); }
    }

    private async Task ServeClientAsync(Stream pipe, Process peer, Guid hello, CancellationToken start,
        CancellationToken stop)
    {
        Guid client = Guid.NewGuid();
        var state = new Registration(peer);
        if (!clients.TryAdd(client, state)) return;
        using var shutdown = stop.Register(state.End);
        try
        {
            peer.Exited += state.OnExit;
            peer.EnableRaisingEvents = true;
            await Wire.SendAsync(pipe, new Reply(hello, generation, client), start);
            // No session effect is possible on an unpaired command lane.
            await state.Paired.WaitAsync(start);
            await ExchangeAsync(pipe, peer, false, client, state.Closed);
        }
        finally
        {
            clients.TryRemove(client, out _);
            peer.Exited -= state.OnExit;
            state.End();
            await sessions.DisconnectAsync(client);
        }
    }

    private async Task ExchangeAsync(Stream pipe, Process peer, bool data, Guid client, CancellationToken ct)
    {
        long sequence = 1;
        while (!ct.IsCancellationRequested)
        {
            var request = await Wire.ReadRequestAsync(pipe, ct);
            if (peer.HasExited) return;
            Reply reply = new(request.RequestId, generation, client);
            bool invalidSequence = request.Sequence != checked(++sequence);
            if (invalidSequence)
                reply = reply with { Error = SessionErrorCodes.BadSequence };
            else if (request.Client != client || request.Generation != generation)
                reply = reply with { Error = SessionErrorCodes.WrongIdentity };
            else
                reply = await sessions.HandleAsync(request, reply, data, ct);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            await Wire.SendAsync(pipe, reply, timeout.Token);
            if (invalidSequence) return;
        }
    }
}
