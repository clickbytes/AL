using AL.SessionHost;

namespace AL.SessionHost.Tests;

internal static class WriterLeaseChecks
{
    internal static void Run()
    {
        var creator = Guid.NewGuid();
        var peer = Guid.NewGuid();
        var lease = new WriterLease(creator);
        var original = lease.Current;
        Check(original.Writer == creator && original.Epoch == 1, "initial writer");
        Check(original.Check(creator, 1) is null && original.Check(peer, 1) == "observer", "initial access");

        Check(lease.Acquire(peer, 1, onlyIfFree: true) == WriterLease.Acquisition.Occupied, "occupied claim");
        Check(!lease.Release(peer) && lease.Current == original, "observer cannot release the writer");
        Check(lease.Acquire(peer, 1, onlyIfFree: false) == WriterLease.Acquisition.Granted, "explicit takeover");
        var taken = lease.Current;
        Check(taken.Writer == peer && taken.Epoch == 2 && taken.Check(peer, 2) is null, "takeover epoch");
        Check(taken.Check(creator, 1) == "stale_epoch" && taken.Check(creator, 2) == "observer",
            "stale epoch takes precedence over observer");
        Check(lease.Acquire(creator, 1, onlyIfFree: false) == WriterLease.Acquisition.Stale, "stale takeover");
        Check(!lease.Release(creator) && lease.Current == taken, "late disconnect preserves the new writer");

        Check(lease.Release(peer), "writer release");
        var vacant = lease.Current;
        Check(vacant.Writer == Guid.Empty && vacant.Epoch == 3, "release advances the epoch");
        Check(lease.Acquire(creator, 2, onlyIfFree: true) == WriterLease.Acquisition.Stale, "stale vacant claim");
        Check(!lease.Release(peer) && lease.Current == vacant, "duplicate release preserves vacancy");
        Check(lease.Acquire(creator, 3, onlyIfFree: true) == WriterLease.Acquisition.Granted, "vacant claim");
        Check(lease.Current.Writer == creator && lease.Current.Epoch == 4 &&
            lease.Current.Check(creator, 1) == "stale_epoch", "returning writer cannot reuse its first epoch");
        Console.WriteLine("PASS writer lease takeover, release, stale epochs and conditional claims");
    }

    private static void Check(bool success, string context)
    {
        if (!success) throw new InvalidOperationException($"Writer lease: {context}");
    }
}
