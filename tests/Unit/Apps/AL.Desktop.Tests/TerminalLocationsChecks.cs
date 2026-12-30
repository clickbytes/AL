using AL.Desktop;
using AL.Session.Contracts;

internal static class TerminalLocationsChecks
{
    internal static void Run()
    {
        CheckWindow();
        CheckCells();
        CheckLinks();
        CheckLocalPaths();
        Console.WriteLine("PASS terminal locations in visible rows, scrollback, wide cells and program links");
    }

    private static void CheckLocalPaths()
    {
        Equal(@"C:\work\src\App.cs", LocalLocation.Resolve(@"..\src\App.cs", @"C:\work\other"));
        Equal(@"C:\work\file.txt", LocalLocation.Resolve("C:/work/file.txt"));
        Equal(null, LocalLocation.Resolve("src/main.rs"));
        Equal(null, LocalLocation.Resolve("src/main.rs", @"\\host\share"));
        foreach (var invalid in new[]
        {
            @"\\host\share\file.cs", @"\\?\C:\temp\file.txt", @"C:ambiguous.txt", @"\root\file.cs",
            @"C:\temp\x.txt:other", @"C:\temp\COM1.log", @"C:\temp\nul.data.txt", @"C:\x.\file.cs"
        })
            Equal(null, LocalLocation.Resolve(invalid, @"C:\work"));
    }

    private static TerminalFrame Frame(int columns, string[] rows, params string[] history) =>
        new(1, columns, rows.Length, 0, 0, true, false, false,
            rows.Select((text, y) => new TerminalRun(y, 0, text, 0, 0)).ToArray(), history);

    private static void CheckWindow()
    {
        var frame = Frame(12, ["am.cs:12:3,", @"D:\test\"], @"C:\old\", "   src/Progr");
        // The wrapped path crosses the boundary between the history and the live screen.
        var live = TerminalLocations.Visible(frame, null, 0);
        Equal(2, live.Count);
        Equal(new TerminalLocation("src/Program.cs", 12, 3), live[0].Location);
        Equal(new CellSelection(new(1, 3), new(2, 9)), live[0].Cells);
        Equal(new TerminalLocation(@"D:\test\"), live[1].Location);
        var scrolled = TerminalLocations.Visible(frame, null, 2);
        Equal(2, scrolled.Count);
        Equal(new TerminalLocation(@"C:\old\"), scrolled[0].Location);
        Equal(live[0], scrolled[1]);
        Equal(live[0], TerminalLocations.Find(frame, null, new(1, 5)));
        Equal(live[0], TerminalLocations.Find(frame, null, new(2, 9)));
        Equal(null, TerminalLocations.Find(frame, null, new(2, 10)));
        Equal(null, TerminalLocations.Find(frame, null, new(2, 12)));
        Equal(null, TerminalLocations.Find(frame, null, new(-1, 0)));
        var alternate = TerminalLocations.Visible(frame with { Alternate = true }, null, 2);
        Equal(1, alternate[^1].Cells.Start.Row);
        Equal(@"D:\test\", alternate[^1].Location?.Path);

        // A long wrapped address must not turn into a shorter, apparently valid address at the scan boundary.
        var longUrl = Frame(10, ["https://ex", .. Enumerable.Repeat("ample-orgx", 45), "/end"]);
        Equal(null, TerminalLocations.Find(longUrl, null, new(0, 3)));
        Equal(1, TerminalLocations.Visible(longUrl, null, 0).Count);
        var cut = Frame(10, ["https://x/", .. Enumerable.Repeat("abcdefghij", 39), "abcdefghi.", "txt"]);
        Equal(null, TerminalLocations.Find(cut, null, new(0, 0)));
    }

    private static void CheckCells()
    {
        var frame = Frame(40, [""]) with
        {
            Runs = [new(0, 0, "界 ", 0, 0, CellWidths: [2, 1]), new(0, 3, @"C:\", 0, 0),
                new(0, 6, "e\u0301界", 0, 0, CellWidths: [1, 2])]
        };
        var location = TerminalLocations.Visible(frame, null, 0).Single();
        Equal("C:\\e\u0301界", location.Location?.Path);
        Equal(new CellSelection(new(0, 3), new(0, 8)), location.Cells);
        Equal(location, TerminalLocations.Find(frame, null, new(0, 8)));
        Equal(null, TerminalLocations.Find(frame, null, new(0, 9)));
    }

    private static void CheckLinks()
    {
        var mixed = Frame(100, [@"C:\dst https://example.org/src/File.cs:1:2 localhost:5173/p ./src/main.cs:42:7"]);
        var hits = TerminalLocations.Visible(mixed, null, 0);
        Equal(4, hits.Count);
        Equal(@"C:\dst", hits[0].Location?.Path);
        Equal("https://example.org/src/File.cs:1:2", hits[1].Link?.Address);
        Equal("http://localhost:5173/p", hits[2].Link?.Address);
        Equal(new TerminalLocation("./src/main.cs", 42, 7), hits[3].Location);
        foreach (var hit in hits) Equal(hit, TerminalLocations.Find(mixed, null, hit.Cells.Start));

        var hidden = Frame(40, [@"C:\code\main.cs", "file:///C:/code/main.cs"]);
        TerminalLink[] refused = [new(0, 3, 4, "file:///C:/other.cs")];
        var only = TerminalLocations.Visible(hidden, refused, 0).Single();
        Equal(true, only.Link?.FromProgram);
        Equal(0, ScreenLocation.Collect([only]).Count);
        Equal(2, ScreenLocation.Collect([hits[0], hits[1], hits[0], hits[1]]).Count);
        Equal(null, only.Location);
        Equal(null, TerminalLocations.Find(hidden, refused, new(0, 9)));
        Equal(only, TerminalLocations.Find(hidden, refused, new(0, 4)));
        var named = Frame(18, ["label", "text"], "old");
        TerminalLink[] liveOnly = [new(1, 0, 4, "https://example.org")];
        Equal(0, TerminalLocations.Visible(named, liveOnly, 1).Count);
        Equal(2, TerminalLocations.Visible(named, liveOnly, 0).Single().Cells.Start.Row);

        var wrapped = Frame(10, ["https://ba", "nk.example"]);
        TerminalLink[] program = [new(1, 3, 7, "https://other.example/")];
        var explicitLink = TerminalLocations.Visible(wrapped, program, 0).Single().Link!;
        Equal(true, LinkPolicy.Check(explicitLink.Address, explicitLink.Text)?.Confirm);
        Equal(null, TerminalLocations.Find(wrapped, program, new(0, 4)));
    }

    private static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"Expected {expected}, received {actual}.");
    }
}
