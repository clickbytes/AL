namespace AL.PtyProbe;

internal static class ReserveExperiment
{
    internal static void Run(string mode)
    {
        using var space = new AddressSpace(singleRange: mode == "B");
        Report("initial", 0, 0, space, mode);
        int error = space.Prepare();
        Report("prepared", 0, error, space, mode);
        for (int attempt = 1; error == 0 && attempt <= AddressSpace.Blocks; attempt++)
        {
            error = space.CommitNext();
            Report("allocate", attempt, error, space, mode);
        }
        space.ReleaseAll();
        Report("released", space.Accepted, 0, space, mode);
        Console.WriteLine($"AL-MEM:{space.Accepted}:{error}:DONE");
    }

    private static void Report(string phase, int attempt, int error, AddressSpace space, string mode)
    {
        var t = space.Inspect();
        Console.WriteLine($"RS:{mode}:{phase}:{attempt}:{error}:{t.Committed}:{t.Reserved}:{t.Free}:WAIT");
        if (Console.ReadKey(intercept: true).KeyChar != 'n')
            throw new InvalidDataException("Expected observation acknowledgement");
    }
}
