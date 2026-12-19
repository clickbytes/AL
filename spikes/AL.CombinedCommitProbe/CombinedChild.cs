namespace AL.PtyProbe;

internal static class CombinedChild
{
    internal static int Run(int maximum)
    {
        using var timer = new Timer(_ => Environment.Exit(3), null, 40000, Timeout.Infinite);
        if (!ControlledScript.AwaitRelease()) return 4;
        CpuLoad.Run(() => Allocate(maximum));
        return 3;
    }

    private static void Allocate(int maximum)
    {
        int sequence = 0;
        using var arena = new ReservedArena();
        var error = arena.Reserve();
        WritePoint("reserve", 0, error, arena.Inspect(), '-', '-');
        if (error != 0) throw new InvalidDataException("Reservation failed");

        int admitted = 0;
        for (int attempt = 1; attempt <= maximum; attempt++)
        {
            Require('n');
            var before = arena.BlockState(attempt);
            if (before != 'R') throw new InvalidDataException("Target block was not reserved");
            error = arena.Commit(attempt);
            var after = arena.BlockState(attempt);
            WritePoint("commit", attempt, error, arena.Inspect(), before, after);
            if (error != 0) break;
            admitted++;
        }

        Require('r');
        arena.Release();
        WritePoint("release", admitted, 0, arena.Inspect(), '-', '-');
        Require('z');
        Console.WriteLine("EV-RECOVERED-z");

        void WritePoint(string phase, int attempt, int error, RegionTotals t,
            char before, char after)
        {
            Console.WriteLine($"EV:{phase}:{attempt}:{error}:{t.Committed}:{t.Reserved}:{t.Free}:{before}:{after}:WAIT#{sequence++}#");
        }
    }

    private static void Require(char key)
    {
        if (Console.ReadKey(intercept: true).KeyChar != key)
            throw new InvalidDataException("Unexpected controller command");
    }
}
