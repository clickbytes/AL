using AL.FailureLog;

internal sealed class FailureLogChecks(DirectoryInfo folder)
{
    private readonly Clock clock = new();

    internal void Entry()
    {
        var log = new FailureLogFile(Path.Combine(folder.FullName, "new", "entry.log"), "1.2.3+abc", clock);
        Check(log.Write("sessions.start\r\n<secret>", Failure("typed text C:\\Users\\someone")), "the entry is written");
        var text = File.ReadAllText(log.Path);
        Check(text.Contains("2026-01-02T03:04:05.000Z build 1.2.3+abc process ") &&
            text.Contains("operation: sessions.start???secret?\n") && text.Contains("System.InvalidOperationException 0x") &&
            text.Contains("caused by: System.IO.IOException 0x") && text.Contains("at FailureLogChecks."), text);
        Check(!text.Contains("typed text") && !text.Contains("someone") && !text.Contains(".cs") && !text.Contains(":\\"),
            "an entry holds no message and no path: " + text);
        Console.WriteLine("PASS an entry has the time, the build, the types and the stack, without messages and paths");
    }

    internal void Repeats()
    {
        var log = new FailureLogFile(Path.Combine(folder.FullName, "repeats.log"), "b", clock);
        bool Same() => log.Write("timer", new InvalidOperationException());
        Check(Same() && !Same() && !Same(), "a repeated failure is written once");
        clock.Now += TimeSpan.FromMinutes(2);
        Check(Same() && File.ReadAllText(log.Path).Contains("repeated 2 times"), "later it is written again with the count");
        Check(log.Write("other", new InvalidOperationException()), "another operation is another failure");
        Console.WriteLine("PASS repeated failures are counted");
    }

    internal void Limit()
    {
        const int limit = 4096;
        var log = new FailureLogFile(Path.Combine(folder.FullName, "limit.log"), "b", clock, limit);
        for (var i = 0; i < 200; i++)
        {
            Check(log.Write("operation " + i, Failure("x")), $"entry {i}");
            Check(new FileInfo(log.Path).Length <= limit, "the file stays below its limit");
        }
        Check(File.ReadAllText(log.Path).Contains("operation 199") && new FileInfo(log.PreviousPath).Length is > 0 and <= limit,
            "the newest entry and one older file remain");
        var tiny = new FailureLogFile(Path.Combine(folder.FullName, "tiny.log"), "b", clock, 100);
        Check(tiny.Write("long", Failure("x")) && new FileInfo(tiny.Path).Length == 100, "an entry is cut at the limit");
        Console.WriteLine("PASS the log never grows past its limit");
    }

    internal void TwoWriters()
    {
        var path = Path.Combine(folder.FullName, "shared.log");
        var logs = Enumerable.Range(0, 2).Select(_ => new FailureLogFile(path, "b", clock)).ToArray();
        using (new FileStream(path, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
            Check(!logs[0].Write("locked", Failure("x")), "a locked file loses the entry and does not throw");
        Check(logs[0].Write("first", Failure("x")) && logs[1].Write("second", Failure("x")), "both write");
        var text = File.ReadAllText(path);
        Check(text.Contains("operation: first\n") && text.Contains("operation: second\n"), "no writer replaces the other");
        Console.WriteLine("PASS two writers share the file");
    }

    internal void Unwritable()
    {
        var file = Path.Combine(folder.FullName, "file");
        File.WriteAllText(file, "");
        Check(!new FailureLogFile(Path.Combine(file, "x.log"), "b").Write("a", new Exception()), "a wrong folder does not throw");
        Console.WriteLine("PASS a folder that cannot be written is ignored");
    }

    private static Exception Failure(string message)
    {
        try
        {
            try { throw new IOException(message); }
            catch (IOException inner) { throw new InvalidOperationException(message, inner); }
        }
        catch (InvalidOperationException failure) { return failure; }
    }

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}

internal sealed class Clock : TimeProvider
{
    internal DateTimeOffset Now = new(2026, 1, 2, 3, 4, 5, TimeSpan.Zero);
    public override DateTimeOffset GetUtcNow() => Now;
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;
    public override long GetTimestamp() => Now.UtcTicks;
}
