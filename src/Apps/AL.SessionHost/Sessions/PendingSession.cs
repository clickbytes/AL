using AL.Resources;
using AL.Session.Contracts;
using global::Modules;

namespace AL.SessionHost;

internal sealed partial class SessionDirectory
{
    // One creation owns this scope until publication. No provider work runs under the admission lock.
    internal sealed class PendingSession : IAsyncDisposable
    {
        private readonly SessionDirectory owner;
        private readonly string domain;
        private readonly ReservationToken reservation;
        private readonly Guid? profileId;
        private ITerminalSession? terminal;
        private int completed;

        internal PendingSession(SessionDirectory owner, string domain, Guid? profileId = null)
        {
            this.owner = owner;
            this.domain = domain;
            this.profileId = profileId;
            if (!owner.admission.TryReserve(domain, out reservation))
                throw new ModuleError(SessionErrorCodes.SessionLimit);
        }

        /// <summary>Set for an agent whose run belongs in the history.</summary>
        internal AgentRunStart? Run { get; set; }

        internal void Adopt(ITerminalSession started)
        {
            if (completed != 0 || terminal is not null) throw new InvalidOperationException();
            terminal = started;
        }

        internal SessionInfo Publish(string label, Guid client, CancellationToken ct)
        {
            if (completed != 0 || terminal is null) throw new InvalidOperationException();
            ct.ThrowIfCancellationRequested();
            var session = owner.CreateOwnedSession(terminal, label, client, profileId);
            ct.ThrowIfCancellationRequested();
            if (!owner.TryPublish(session, reservation, domain, Run)) throw new ModuleError(SessionErrorCodes.SessionConflict);
            // Even a failed response after TryPublish must leave the live session in the directory.
            completed = 1;
            return session.Describe(client);
        }

        public async ValueTask DisposeAsync()
        {
            if (Interlocked.Exchange(ref completed, 1) != 0) return;
            try
            {
                if (terminal is not null) await terminal.DisposeAsync();
            }
            finally { owner.admission.Release(reservation); }
        }
    }
}
