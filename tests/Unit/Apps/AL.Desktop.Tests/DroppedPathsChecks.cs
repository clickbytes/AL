using AL.Desktop;

internal static class DroppedPathsChecks
{
    internal static void Run()
    {
        string[] shells = ["pwsh", "powershell", "cmd", "custom", "codex", "generic", "git-bash", "wsl"];

        // A path with a space.
        Forms(@"C:\a b\file.txt", @"'C:\a b\file.txt'", "\"C:\\a b\\file.txt\"", "'C:/a b/file.txt'",
            "'/mnt/c/a b/file.txt'");
        // A path with a single quote.
        Forms(@"C:\a b\it's.txt", @"'C:\a b\it''s.txt'", "\"C:\\a b\\it's.txt\"", @"'C:/a b/it'\''s.txt'",
            @"'/mnt/c/a b/it'\''s.txt'");
        // A path with non-ASCII characters needs no quotes in the Windows form.
        Forms(@"D:\zażółć\界.txt", @"'D:\zażółć\界.txt'", @"D:\zażółć\界.txt", "'D:/zażółć/界.txt'",
            "'/mnt/d/zażółć/界.txt'");
        // A folder loses the closing separator, the root of a drive keeps it.
        Forms(@"C:\a b\", @"'C:\a b'", "\"C:\\a b\"", "'C:/a b'", "'/mnt/c/a b'");
        Forms(@"C:\", @"'C:\'", @"C:\", "'C:/'", "'/mnt/c/'");
        // Curly quotes end a string in PowerShell too.
        Equal("'C:\\Tom\u2019\u2019s'", Text("pwsh", "C:\\Tom\u2019s"));
        foreach (var name in new[] { "a&b", "a(1)", "a^b", "a%b%", "a;b", "a,b" })
            Equal($"\"C:\\{name}\"", Text("cmd", $@"C:\{name}"));

        // Several paths keep the order of the drop.
        Equal(@"'C:\b' 'C:\a'", DroppedPaths.For("pwsh", [@"C:\b", @"C:\a"]).Text);
        Equal("C:\\b \"C:\\a c\"", DroppedPaths.For("cmd", [@"C:\b", @"C:\a c"]).Text);

        // A network path.
        var share = @"\\server\share\a b.txt";
        Equal($"'{share}'", Text("pwsh", share));
        Equal($"\"{share}\"", Text("cmd", share));
        Equal("'//server/share/a b.txt'", Text("git-bash", share));
        Refused("This path has no form in WSL.", "wsl", share);
        Refused("This path has no form in WSL.", "wsl", @"C:\ok", share);

        foreach (var shell in shells)
            foreach (var name in new[] { "C:\\a\nb", "C:\\a\rb", "C:\\a\tb", "C:\\a\u001bb", "C:\\a\u0085b", "C:\\a\u2028b" })
                Refused(DroppedPaths.ControlCharacter, shell, name);
        Refused("Files on this computer cannot be opened in an SSH terminal.", "ssh", @"C:\a");
        Refused(DroppedPaths.NoPath, "pwsh", @"C:\a", "");

        // Nothing that a drop types presses Enter, with or without the bracket of a paste.
        foreach (var shell in shells)
            foreach (var part in new PasteParts(DroppedPaths.For(shell, [@"C:\a b", @"C:\c"]).Text!, false).Parts)
                if (part.Contains('\r') || part.Contains('\n')) throw new InvalidOperationException("A drop sends Enter.");
        Console.WriteLine("PASS dropped paths: every shell form, spaces, quotes, non-ASCII, shares and refusals");
    }

    private static void Forms(string path, string powerShell, string windows, string gitBash, string wsl)
    {
        foreach (var shell in new[] { "pwsh", "powershell" }) Equal(powerShell, Text(shell, path));
        foreach (var shell in new[] { "cmd", "custom", "codex", "generic", "" }) Equal(windows, Text(shell, path));
        Equal(gitBash, Text("git-bash", path));
        Equal(wsl, Text("wsl", path));
    }

    private static string? Text(string shell, string path) => DroppedPaths.For(shell, [path]).Text;

    private static void Refused(string reason, string shell, params string[] paths) =>
        Equal(new DroppedText(null, reason), DroppedPaths.For(shell, paths));

    private static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"Expected {expected}, received {actual}.");
    }
}
