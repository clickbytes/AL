using AL.Desktop;
using AL.Session.Contracts;

internal static class TerminalLinkChecks
{
    internal static void Run()
    {
        CheckScreen();
        CheckPolicy();
    }

    private static TerminalFrame Frame(int columns, string[] rows, params string[] history) =>
        new(1, columns, rows.Length, 0, 0, true, false, false,
            rows.Select((text, y) => new TerminalRun(y, 0, text, 0, 0)).ToArray(), history);

    private static string? At(TerminalFrame frame, int row, int column, TerminalLink[]? links = null) =>
        TerminalLinks.Find(frame, links, new(row, column))?.Address;

    private static void CheckScreen()
    {
        var frame = Frame(40, ["see (https://a.example/x_(y)). ok", "<http://b.example/?q=1,2>, end"]);
        Equal("https://a.example/x_(y)", At(frame, 0, 5));
        Equal("https://a.example/x_(y)", At(frame, 0, 27));
        Equal(null, At(frame, 0, 4));
        Equal(null, At(frame, 0, 28));
        Equal("http://b.example/?q=1,2", At(frame, 1, 1));
        Equal(new CellSelection(new(1, 1), new(1, 23)), TerminalLinks.Find(frame, null, new(1, 9))!.Cells);
        Equal(null, At(Frame(40, ["xhttp://a.example https:// http:/b"]), 0, 2));
        Equal(null, At(Frame(40, ["https://"]), 0, 2));
        Equal("https://a.example/p", At(Frame(40, ["│https://a.example/p│"]), 0, 3));
        Equal(null, At(frame, 9, 0));

        // Two full rows continue the address, in the history and across its end.
        var wrapped = Frame(10, ["ample/abcd", "ef. next"], "https://ex");
        foreach (var (row, column) in new[] { (0, 0), (1, 5), (2, 1) })
            Equal("https://example/abcdef", At(wrapped, row, column));
        Equal(null, At(wrapped, 2, 2));
        Equal(new CellSelection(new(0, 0), new(2, 1)), TerminalLinks.Find(wrapped, null, new(1, 0))!.Cells);
        Equal(null, At(Frame(12, ["https://a.io", "", "x"]), 1, 0));
        Equal("https://a.io", At(Frame(13, ["https://a.io", "next"]), 0, 0));

        // A wide character takes two columns, before the address and inside it.
        var wide = Frame(40, []) with
        {
            Rows = 1,
            Runs = [new(0, 0, "界", 0, 0, CellWidths: [2]), new(0, 2, " https://a.example/", 0, 0),
                new(0, 21, "界", 0, 0, CellWidths: [2]), new(0, 23, "z", 0, 0)]
        };
        Equal("https://a.example/界z", At(wide, 0, 22));
        Equal("https://a.example/界z", At(wide, 0, 3));
        Equal(null, At(wide, 0, 1));
        Equal(23, TerminalLinks.Find(wide, null, new(0, 3))!.Cells.End.Column);

        var named = Frame(10, ["go https:/", "/a.example"], "old");
        TerminalLink[] links = [new(0, 3, 7, "https://b.example/"), new(1, 0, 10, "https://b.example/")];
        var hit = TerminalLinks.Find(named, links, new(2, 4))!;
        Equal("https://b.example/", hit.Address);
        Equal("https://a.example", hit.Text);
        Equal(true, hit.FromProgram);
        Equal(new CellSelection(new(1, 3), new(2, 9)), hit.Cells);
        Equal("https://a.example", At(named, 1, 4));
        // A link on a part of an address counts as the whole address that the screen shows there.
        var part = Frame(40, ["│https://github.com/login│ (see docs)"]);
        TerminalLink[] parts = [new(0, 9, 6, "https://evil.example/"), new(0, 32, 4, "https://b.example/")];
        Equal("github https://github.com/login", TerminalLinks.Find(part, parts, new(0, 10))!.Text);
        Equal("docs docs)", TerminalLinks.Find(part, parts, new(0, 33))!.Text);
        var joined = TerminalLinks.Find(Frame(40, ["xx_bank.com_yy"]), [new(0, 3, 8, "https://evil.example/")], new(0, 4))!;
        Equal(true, LinkPolicy.Check(joined.Address, joined.Text)!.Confirm);
        var split = Frame(10, ["https://ba", "nk.example"]);
        Equal(true, TerminalLinks.Find(split, [new(1, 3, 7, "https://evil.example/")], new(1, 4))!.Text
            .Contains("https://bank.example", StringComparison.Ordinal));
        // Program links belong to the visible screen only, so a history row reads its text.
        Equal(null, At(named, 0, 1, links));
        Console.WriteLine("PASS links on screen: punctuation, wrapping, history, wide characters and program links");
    }

    private static void CheckPolicy()
    {
        static string? Target(string address) => LinkPolicy.Check(address)?.Target;
        Equal("https://a.example/p?q=1#f", Target("https://a.example/p?q=1#f"));
        Equal("http://a.example:8080/", Target("HTTP://A.Example:8080/"));
        Equal("https://xn--bcher-kva.example/ü", Target("https://bücher.example/ü"));
        Equal("https://xn--80ak6aa92e.com", Target("https://аррӏе.com"));
        Equal("http://127.0.0.1/", Target("http://127.0.0.1/"));
        Equal("http://[::1]:5/x", Target("http://[::1]:5/x"));
        foreach (var refused in new[]
        {
            "", "file:///c:/x", "\\\\server\\share", "//server/share", "C:\\x.exe", "ftp://a.example/",
            "mailto:a@a.example", "javascript:alert(1)", "vscode://file/x", "http:a.example", "http://", "http:///x",
            "https://user@a.example/", "https://a.example:pw@b.example/", "https://a.example%2f@b.example/",
            "https://a%2eexample/", "https://a.example\\@b.example/", "https://a.example/\u202Egnp",
            "https://a\u200B.example/", "https://a.example/\u0007", "https://a.example/a b", "https://a.exa\u00ADmple/",
            "https://a.example/\uFEFF", "https://a.example/\uD800", " https://a.example/",
            "https://a.example/" + new string('a', LinkPolicy.AddressLimit)
        })
            Equal(null, Target(refused));

        static bool? Confirm(string text) => LinkPolicy.Check("https://www.a.example.com/x", text)?.Confirm;
        foreach (var same in new[] { "click here", "a.example.com", "https://a.example.com/other", "README.md",
            "main.rs", "see https://www.a.example.com/x.", "v1.2.3" })
            Equal(false, Confirm(same));
        foreach (var other in new[] { "b.example.com", "https://b.example.com/x", "go to www.bank.com now",
            "https://a.example.com@b.example.com/", "а.example.com", "bank.com/login", "a.example.com.evil.io" })
            Equal(true, Confirm(other));
        Equal(true, Confirm(string.Concat(Enumerable.Repeat("a\u0301", 5000))));
        Equal("https://a.example/%22%20x%22", Target("https://a.example/\"%20x\""));
        var host = "https://www.bank.com." + new string('a', 60) + ".evil.example";
        Equal(host + "/x", TerminalLinkHover.Shorten(host + "/x"));
        Equal(true, TerminalLinkHover.Shorten(host + "/" + new string('b', 500)) is var shown &&
            shown.StartsWith(host + "/b", StringComparison.Ordinal) && shown.Length < host.Length + 170);
        Console.WriteLine("PASS link policy: web addresses only, punycode, hidden characters and other hosts");
    }

    private static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"Expected {expected}, received {actual}.");
    }
}
