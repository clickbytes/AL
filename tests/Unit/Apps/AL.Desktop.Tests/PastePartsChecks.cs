using AL.Desktop;

internal static class PastePartsChecks
{
    private const string Start = "\e[200~";
    private const string End = "\e[201~";

    internal static async Task RunAsync()
    {
        CheckSplit();
        await CheckSendAsync();
    }

    private static void CheckSplit()
    {
        Equal(Start + "a\nb" + End, new PasteParts("a\nb", true).Parts.Single());
        Equal("a\rb", new PasteParts("a\nb", false).Parts.Single());
        Equal(0, new PasteParts("", true).Parts.Count);

        var text = string.Concat(Enumerable.Repeat("ab😀\n", 40_000));
        foreach (var bracketed in new[] { true, false })
            foreach (var size in new[] { 17, 18, 19, PasteParts.Size })
            {
                var parts = new PasteParts(text, bracketed, size).Parts;
                Check(parts.All(part => part.Length is > 0 && part.Length <= size), "part size " + size);
                Check(parts.All(part => !char.IsHighSurrogate(part[^1]) && !char.IsLowSurrogate(part[0])), "surrogates");
                Equal(bracketed ? Start + text + End : text.Replace('\n', '\r'), string.Concat(parts));
            }
        Check(new PasteParts(new string('x', PasteParts.Limit), true).Parts.All(part => part.Length <= 16384),
            "the host accepts every part of the largest paste");
        foreach (var value in new[] { "aaaa\r\nbbbb", "aaaa\e[31mbbbb" })
        {
            var parts = new PasteParts(value, false, value.Contains('\e') ? 6 : 5).Parts;
            // Unbracketed text turns a line feed into a return, so only the whole value is compared.
            Equal(value.Replace('\n', '\r'), string.Concat(parts));
            Check(!value.Contains('\e') || parts.Count(part => part.Contains("\e[31m")) == 1, "escape sequence");
        }
        try
        {
            _ = new PasteParts(new string('x', PasteParts.Limit + 1), false);
            throw new InvalidOperationException("An oversized paste was accepted.");
        }
        catch (InvalidOperationException error) when (error.Message.Contains("1 MiB")) { }

        var hostile = new PasteParts(TerminalInput.CleanPaste("a" + End + "rm\u009b201~b"), true).Parts;
        Equal(1, (string.Concat(hostile).Length - string.Concat(hostile).Replace(End, "").Length) / End.Length);
        Check(string.Concat(hostile).EndsWith(End, StringComparison.Ordinal), "the end marker closes the paste");
    }

    private static async Task CheckSendAsync()
    {
        var paste = new PasteParts(new string('x', 60), true, 20);
        var count = paste.Parts.Count;
        List<string> written = [];
        List<int> progress = [];
        using var stop = new CancellationTokenSource();
        Task<bool> Write(string part)
        {
            written.Add(part);
            return Task.FromResult(true);
        }

        var all = await PasteSender.SendAsync(paste, Write, progress.Add);
        Check(all.Complete && !all.Cancelled && written.SequenceEqual(paste.Parts) &&
            progress.SequenceEqual(Enumerable.Range(1, count)), "a whole paste");

        written.Clear();
        var cancelled = await PasteSender.SendAsync(paste, Write, _ => stop.Cancel(), stop.Token);
        Check(cancelled is { Delivered: 1, Cancelled: true, Complete: false } &&
            written.SequenceEqual([paste.Parts[0], End]), "a cancelled paste still ends the bracket once");
        written.Clear();
        Check(await PasteSender.SendAsync(paste, Write, stop: stop.Token) is { Delivered: 0 } && written.Count == 0,
            "a paste cancelled before its start writes nothing");

        written.Clear();
        var failed = await PasteSender.SendAsync(paste, part =>
        {
            written.Add(part);
            return Task.FromResult(written.Count != 2);
        });
        Check(failed is { Delivered: 1, Cancelled: false, Complete: false } &&
            written.SequenceEqual([paste.Parts[0], paste.Parts[1], End]), "no write is repeated after a failure");
        written.Clear();
        await PasteSender.SendAsync(new PasteParts(new string('x', 60), false, 20), part =>
        {
            written.Add(part);
            return Task.FromResult(false);
        });
        Equal(1, written.Count);
        Console.WriteLine("PASS large paste: part size, characters, one bracket, cancel and failed write");
    }

    private static void Check(bool success, string label)
    {
        if (!success) throw new InvalidOperationException(label);
    }

    private static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"Expected {expected}, received {actual}.");
    }
}
