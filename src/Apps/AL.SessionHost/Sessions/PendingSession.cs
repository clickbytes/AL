using AL.Runtime.Resources;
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
        private ITerminalSession? terminal;
        private int completed;

        internal PendingSession(SessionDirectory owner, string domain)
        {
            this.owner = owner;
            this.domain = domain;
            // Reservation identity must be independent of the eventual session ID.
            var ceiling = SessionDomainPolicy.SessionCeiling;
            if (owner.admission.TryReserve(Guid.NewGuid(), domain, SessionDomainPolicy.DefaultReservation, ceiling, out reservation)
                != AdmissionResult.Accepted)
                throw new ModuleError(SessionErrorCodes.SessionLimit);
        }

        internal void Adopt(ITerminalSession started)
        {
            if (completed != 0 || terminal is not null) throw new InvalidOperationException();
            terminal = started;
        }

        internal SessionInfo Publish(string label, Guid client, CancellationToken ct)
        {
            if (completed != 0 || terminal is null) throw new InvalidOperationException();
            ct.ThrowIfCancellationRequested();
            var session = owner.CreateOwnedSession(terminal, label, client, reservation);
            ct.ThrowIfCancellationRequested();
            if (!owner.TryPublish(session, reservation, domain)) throw new ModuleError(SessionErrorCodes.SessionConflict);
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
