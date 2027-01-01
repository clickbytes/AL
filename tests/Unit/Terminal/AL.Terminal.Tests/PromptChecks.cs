using System.Text;
using AL.Session.Contracts;
using AL.Terminal;

/// <summary>The prompt rows and the reported folder of a screen, and what each shell gets to report them.</summary>
internal static class PromptChecks
{
    private const string Prompt = "\e]133;D\a\e]133;A\a";

    internal static void Run()
    {
        CheckRows();
        CheckBounds();
        CheckFolders();
        CheckIntegration();
        Console.WriteLine("PASS prompt rows through history, forged and split marks, reported folders and shell integration");
    }

    private static void CheckRows()
    {
        using var screen = new TerminalScreen(20, 4);
        Feed(screen, "start\r\n");
        for (var i = 1; i <= 3; i++) Feed(screen, $"{Prompt}P{i}>\r\nout{i}\r\n");
        var read = screen.ReadPrompts();
        Check(read is { Alternate: false, Folder: null, History: 4 } && read.Offset == screen.Offset &&
            read.Rows.SequenceEqual([1, 3, 5]), "rows are counted from the oldest history row");
        var history = screen.ReadPage(read.Offset, 0, 100);
        Check(history.Total == read.History && history.Rows[1] == "P1>" && history.Rows[3] == "P2>",
            "the rows are those of the history pages");
        read.Rows[0] = 99;
        Check(screen.ReadPrompts().Rows[0] == 1, "each reader gets its own rows");

        // One sequence in many parts, and marks repeated on one row.
        foreach (var part in (string[])["\e]13", "3;", "D\a\e]133;A", "\a"]) Feed(screen, part);
        Feed(screen, $"{Prompt}{Prompt}P4>");
        Check(screen.ReadPrompts().Rows.SequenceEqual([1, 3, 5, 7]), "a split and repeated mark is one prompt");
        Feed(screen, "\r\n\e]133;\a\e]133;Z\a\e]133;A;" + new string('x', 100_000));
        Check(screen.ReadPrompts().Rows.SequenceEqual([1, 3, 5, 7]), "unknown and unfinished marks add nothing");
        Check(screen.TakeAnswers().Length == 0, "a mark never answers the program");

        Feed(screen, "\a\e[?1049h" + Prompt + "full screen");
        Check(screen.ReadPrompts() is { Alternate: true, Rows.Length: 0 }, "a full-screen program has no prompts");
        Feed(screen, "\e[?1049l\e[H\e[2J\e[3J");
        var cleared = screen.ReadPrompts();
        // Erasing keeps the marks of the screen rows. No jump goes to a screen row.
        Check(cleared.History == 0 && cleared.Rows.All(row => row < 4), $"cleared history takes its prompts along: {cleared.History} {string.Join(",", cleared.Rows)}");
    }

    private static void CheckBounds()
    {
        using var screen = new TerminalScreen(20, 4);
        var many = new StringBuilder();
        for (var i = 0; i < TerminalPrompts.Limit + 200; i++) many.Append(Prompt).Append("p\r\n");
        Feed(screen, many.ToString());
        var read = screen.ReadPrompts();
        Check(read.Rows.Length == TerminalPrompts.Limit && read.Rows[^1] == read.History + 2 &&
            read.Rows[0] == read.Rows[^1] - TerminalPrompts.Limit + 1, "only the newest prompts stay");
    }

    private static void CheckFolders()
    {
        using var screen = new TerminalScreen(20, 4);
        string? Folder(string report)
        {
            Feed(screen, $"\e]{report}\a");
            return screen.ReadPrompts().Folder;
        }

        Check(Folder(@"9;9;C:\work dir\zażółć") == @"C:\work dir\zażółć", "OSC 9;9");
        Check(Folder("9;9;\"D:\\a;b\"") == @"D:\a;b", "a quoted OSC 9;9");
        Check(Folder("7;file:///C:/a%20b") == @"C:\a b", "OSC 7");
        Check(Folder($"7;file://{Environment.MachineName}/C:/here") == @"C:\here", "OSC 7 of this computer");
        foreach (var refused in (string[])["9;9;relative", @"9;9;\\server\share", "9;9;C:", "9;9;/home/user",
            @"9;9;C:\a:stream", @"9;9;\\?\C:\x", "9;9;C:\\a\u202Eb", "7;file://elsewhere/C:/x", "7;http://x/C:/x",
            "7;file:///C:/a%00b", "7;file:///c/Users", "9;9;C:\\" + new string('a', TerminalPrompts.FolderLimit)])
            Check(Folder(refused) is null, $"refused folder {refused[..Math.Min(refused.Length, 40)]}");
    }

    private static void CheckIntegration()
    {
        var catalog = ShellCatalog.BuiltIn;
        foreach (var requested in (string[])["wsl", "custom", "unknown"])
            Check(catalog.Prompts(requested) is null, $"{requested} starts unchanged");
        foreach (var shell in (string[])["pwsh", "powershell", "cmd", "git-bash"])
        {
            var (bare, own) = (catalog.Prompts(shell)!, catalog.Prompts(KnownShells.WithProfile(shell))!);
            Check(own.Arguments == bare.Arguments && (own.Variables is null) == (bare.Variables is null),
                $"{shell} marks its prompts also with the startup files of the person");
        }
        foreach (var requested in (string[])["pwsh", "powershell"])
        {
            var prompts = catalog.Prompts(requested)!;
            Check(prompts.Environment(null) is null && prompts.Extend("-NoLogo").StartsWith("-NoLogo -NoExit -Command \"",
                StringComparison.Ordinal) && prompts.Arguments!.Count(c => c == '"') == 2, $"{requested} one argument");
        }

        var account = new Dictionary<string, string> { ["ACCOUNT"] = "kept", ["Prompt"] = "own$G" };
        var cmd = Block(catalog.Prompts("cmd")!.Environment(account));
        Check(cmd.Count == 2 && cmd["ACCOUNT"] == "kept" && cmd["PROMPT"].StartsWith("$E]133;D", StringComparison.Ordinal) &&
            cmd["PROMPT"].EndsWith("own$G", StringComparison.Ordinal), "cmd keeps the prompt and the variables of the account");
        Check(account["Prompt"] == "own$G", "the given environment is not changed");
        var inherited = Block(catalog.Prompts("cmd")!.Environment(null));
        Check(inherited.ContainsKey("SystemRoot"), "cmd keeps the inherited environment");
        var bash = Block(catalog.Prompts("git-bash")!.Environment(new Dictionary<string, string>
            { ["PROMPT_COMMAND"] = "history -a" }));
        Check(bash["PROMPT_COMMAND"].StartsWith("history -a\n", StringComparison.Ordinal) && !bash.ContainsKey("PS1"),
            "Git Bash keeps its prompt and its own command");
    }

    private static Dictionary<string, string> Block(char[]? block) => new string(block!).Split('\0',
        StringSplitOptions.RemoveEmptyEntries).Select(entry => entry.Split('=', 2))
        .ToDictionary(pair => pair[0], pair => pair[1], StringComparer.OrdinalIgnoreCase);

    private static void Feed(TerminalScreen screen, string text) => screen.Feed(Encoding.UTF8.GetBytes(text));

    private static void Check(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
