using AL.Desktop;
using AL.Session.Contracts;
using AL.Workspaces;

internal static class TerminalFolderChecks
{
    internal static void Run()
    {
        if (!OperatingSystem.IsWindows()) return;
        var root = Directory.CreateTempSubdirectory("al folders ");
        try
        {
            var path = root.FullName;
            static TerminalFrame Frame(string text) => new(1, text.Length + 5, 1, text.Length, 0,
                true, false, false, [new(0, 0, text, 0, 0)], []);
            var ps = Frame($"PS {path}> ");
            var wrapped = new TerminalFrame(1, 10, 2, 5, 1, true, false, false,
                [new(0, 0, @"PS C:\abcd", 0, 0), new(1, 0, "efg> ", 0, 0)], []);
            if (TerminalFolders.Suggest("pwsh", wrapped, allowWrap: true) != @"C:\abcdefg" ||
                TerminalFolders.Suggest("pwsh", wrapped) != null)
                throw new InvalidOperationException("Wrapped prompt must only inform the footer.");
            if (TerminalFolders.Suggest("pwsh", ps) != path || TerminalFolders.Suggest("powershell", ps) != path ||
                TerminalFolders.Suggest("cmd", Frame($"{path}>")) != path ||
                TerminalFolders.Suggest("cmd", ps) != null ||
                TerminalFolders.Suggest("pwsh", ps with { Alternate = true }) != null ||
                TerminalFolders.Suggest("pwsh", ps with { CursorColumn = 0 }) != null ||
                TerminalFolders.Suggest("pwsh", Frame(@"PS \\server\file> ")) != null ||
                TerminalFolders.Suggest("pwsh", Frame(@"PS C:\x> echo hi> ")) != null ||
                TerminalFolders.Suggest("pwsh", Frame("PS C:\\x\u202eabc> ")) != null)
                throw new InvalidOperationException("Unexpected prompt folder suggestion");

            var link = new WorkspaceSessionLink(Guid.NewGuid(), Guid.NewGuid());
            var other = new WorkspaceSessionLink(link.OwnerGeneration, Guid.NewGuid());
            var store = new TerminalArchiveStore(path);
            var sub = Directory.CreateDirectory(Path.Combine(path, "child"));
            if (!TerminalFolders.Save(store, link, path) || !TerminalFolders.Save(store, other, sub.FullName) ||
                TerminalFolders.Resolve(store, link, "") != path ||
                TerminalFolders.Resolve(store, other, "") != sub.FullName ||
                TerminalFolders.Resolve(store, other, path) != path ||
                TerminalFolders.Resolve(store, link with { OwnerGeneration = Guid.NewGuid() }, "") != "" ||
                TerminalFolders.Save(store, link, @"\\server\share"))
                throw new InvalidOperationException("Recovery folder identity, validation or override");
            sub.Delete();
            if (TerminalFolders.Resolve(store, other, "") != "")
                throw new InvalidOperationException("Deleted folder remained eligible");
            Console.WriteLine("PASS writer prompt suggestions, per-terminal DPAPI folder recovery, override and fallback");
        }
        finally { root.Delete(true); }
    }
}
