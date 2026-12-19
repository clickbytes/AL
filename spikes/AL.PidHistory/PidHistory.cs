using System;
using System.Globalization;

namespace AL.PtyProbe;

internal sealed record PidCheck(uint Pid, string CreatedFileTime, bool Reused,
    bool RejectedPrior, bool AcceptedCurrent, string? PriorCreated);

internal static class PidHistory
{
    internal static PidCheck Observe(ProcessLease live, string historyPath)
    {
        uint pid = live.Pid;
        long created = live.CreatedFileTime;
        long? prior = PriorIdentity.Latest(historyPath, pid, created);
        long? read = null;
        void ReadIdentity() => read = live.CreatedFileTime;

        bool rejected = prior is long old &&
            !live.TryOperate(pid, old, ReadIdentity) && read is null;
        read = null;
        bool accepted = live.TryOperate(pid, created, ReadIdentity) && read == created;
        return new PidCheck(pid, created.ToString(CultureInfo.InvariantCulture), prior.HasValue,
            rejected, accepted, prior?.ToString(CultureInfo.InvariantCulture));
    }
}
