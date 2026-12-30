using AL.Desktop;

internal static class TerminalLocationTextChecks
{
    internal static void Run()
    {
        At(@"Build C:\src\Main.cs(42,13): error CS0103", @"C:\src\Main.cs(42,13)", @"C:\src\Main.cs", 42, 13);
        At("See \"D:/my folder/a.md\":81:5.", "D:/my folder/a.md\":81:5", "D:/my folder/a.md", 81, 5);
        At(@"File 'C:\my folder\test.txt',", @"C:\my folder\test.txt");
        At(@"Output in E:\build\dist\.", @"E:\build\dist\");
        At("🔧 (src/Parser.cs:17:9).", "src/Parser.cs:17:9", "src/Parser.cs", 17, 9);
        At(@"..\lib\parser.rs:9", @"..\lib\parser.rs:9", @"..\lib\parser.rs", 9);
        At("./build.sh", "./build.sh");
        At("Open ./docs", "./docs");
        At("see [Program.cs(3, 5)]", "Program.cs(3, 5)", "Program.cs", 3, 5);
        At("read build.log.", "build.log");
        At(@"at Api.Run() in D:\app\Main.cs:line 42", @"D:\app\Main.cs:line 42", @"D:\app\Main.cs", 42);
        At("File \"src/my script.py\", line 17, in main", "src/my script.py\", line 17", "src/my script.py", 17);
        At(@"see C:\src\Program(2).cs", @"C:\src\Program(2).cs");
        At(@"warning: 'missing  C:\src\file.cs", @"C:\src\file.cs");
        At("path=\"a.cs\"(10,4)", "a.cs\"(10,4)", "a.cs", 10, 4);
        At(@"Path=C:\build(2026)\dir,name\file.cs", @"C:\build(2026)\dir,name\file.cs");
        At(@"path=src/main.rs:11:12", "src/main.rs:11:12", "src/main.rs", 11, 12);
        At("Ready (localhost:5173/path?q=1).", "localhost:5173/path?q=1", "http://localhost:5173/path?q=1");
        At("localhost:8080", "localhost:8080", "http://localhost:8080");
        At("https://example.test/a.cs ./src/main.rs", "./src/main.rs");
        var paths = TerminalLocationText.Find("one.cs:7 two.js:4:2").Select(match => match.Location);
        if (!paths.SequenceEqual([new TerminalLocation("one.cs", 7), new TerminalLocation("two.js", 4, 2)]))
            throw new InvalidOperationException("Expected adjacent source locations in order.");
        if (!TerminalLocationText.Find("foo.cs,bar.js").Select(hit => hit.Location.Path).SequenceEqual(["foo.cs", "bar.js"]))
            throw new InvalidOperationException("Expected both names in a compact file list.");

        foreach (var invalid in new[]
        {
            @"\\server\share\file.txt", @"\\?\C:\temp\file.cs", @"\\.\pipe\al", "//server/file.cs", "/etc/passwd",
            "file:///C:/project/a.cs", "ssh://example.org/a.cs", @"C:drive-relative.txt", @"C:\dir\file.txt:ads",
            "path=file:///C:/bad", @"C:\work\NUL.txt", @"D:\COM1", @"C:\LPT2",
            "build.log:0", "file.cs(0,3)", "file.cs:1:0", "file.cs(12,2147483648)", "file.cs:2147483648",
            "localhost:0", "localhost:65536", "localhost:3000@other.example", "otherhost:3000",
            "localhost:1234.bad", "v1.2.3", "12/31/2026", "example.com", "read/write", "https://example.org/main.rs:22",
            "C:\\project\\a\u202eb.cs", "C:\\" + new string('a', 5000) + ".cs"
        })
        {
            if (TerminalLocationText.Find(invalid).Any())
                throw new InvalidOperationException("Unexpected location in " + invalid[..Math.Min(invalid.Length, 90)]);
        }
        Console.WriteLine("PASS terminal location spans, source positions, localhost and refused tokens");
    }

    private static void At(string text, string expected, string? path = null, int? line = null, int? column = null)
    {
        var match = TerminalLocationText.Find(text).Single();
        var index = text.IndexOf(expected, StringComparison.Ordinal);
        if (match != new LocationMatch(index, expected.Length, new(path ?? expected, line, column)))
            throw new InvalidOperationException($"Unexpected location in {text}: {match}");
    }
}
