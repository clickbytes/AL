using static AL.Agents.Tests.Checks;

namespace AL.Agents.Tests;

/// <summary>Searches a made-up user profile, never the real one.</summary>
internal static class FinderChecks
{
    internal static void Run()
    {
        var root = Directory.CreateTempSubdirectory("al-finder-");
        try
        {
            var home = Directory.CreateDirectory(Path.Combine(root.FullName, "home")).FullName;
            string Folder(string name, string? entry)
            {
                var folder = Directory.CreateDirectory(Path.Combine(home, name)).FullName;
                if (entry is not null) File.WriteAllText(Path.Combine(folder, entry), "never read");
                return folder;
            }
            var standard = Folder(".claude", ".credentials.json");
            var work = Folder(".claude-work", ".claude.json");
            Folder(".claude-backup", null);
            Folder(".claudette", "settings.json");
            Folder(".claude-codex", "auth.json");
            Folder("claude-work", "settings.json");
            File.WriteAllText(Path.Combine(home, ".claude-file"), "");
            var codex = Folder(".codex_work", "config.toml");
            var elsewhere = Folder(@"tools\.codex", "auth.json");
            var detached = Folder(@".al\accounts\codex\Work", "auth.json");
            Folder(@".al\accounts\codex\Unused", null);
            LinkOrSkip(Path.Combine(home, ".claude-link"), work);

            // Files that cannot be opened show that names are enough.
            using var locked = new FileStream(Path.Combine(work, ".claude.json"), FileMode.Open, FileAccess.Read, FileShare.None);
            var finder = new AgentAccountFinder(home, name => name == "CODEX_HOME" ? elsewhere + "\\" : null);
            var before = Snapshot(home);
            var found = finder.Find(AgentCatalog.BuiltIn, []);
            Check(found.SequenceEqual([new("claude", standard, "Default", true), new("claude", work, "Work", false),
                new("codex", codex, "Work", false), new("codex", elsewhere, "Codex", false),
                new("codex", detached, "Work 2", false)]), "found: " + string.Join(", ", found));
            Check(Snapshot(home).SequenceEqual(before), "a search changes nothing");

            AgentProfile[] known = [new(Guid.NewGuid(), "Work", "claude", new ConfigDirectoryAccount(standard.ToUpperInvariant())),
                new(Guid.NewGuid(), "work", "codex", new ConfigDirectoryAccount(work))];
            found = finder.Find(AgentCatalog.BuiltIn, known);
            Check(found.All(account => account.Directory != standard) &&
                found.Single(account => account.Directory == work).SuggestedName == "Work 2" &&
                found.Single(account => account.Directory == codex).SuggestedName == "Work 2", "known folders and names are not offered");

            var store = new AgentProfileStore(Path.Combine(root.FullName, "profiles.json"));
            foreach (var account in finder.Find(AgentCatalog.BuiltIn, store.List()))
                store.Attach(account.SuggestedName, account.AdapterId, account.Directory);
            Check(store.List().Count == 5 && finder.Find(AgentCatalog.BuiltIn, store.List()).Count == 0, "every found account can be added");

            foreach (var variable in (string[])["relative", @"\\server\share\.codex", "C:\\", "\0"])
                Check(new AgentAccountFinder(Path.Combine(root.FullName, "absent"), _ => variable)
                    .Find(AgentCatalog.BuiltIn, []).Count == 0, $"unusable places are skipped: '{variable}'");
            var parent = finder.NewAccountParent(AgentCatalog.BuiltIn.Find("claude")!);
            Check(parent == Path.Combine(home, ".al", "accounts", "claude") && !Directory.Exists(parent), "a suggestion creates nothing");
            var created = store.CreateNew("Fresh", "claude", Path.Combine(parent, "Fresh"));
            Check(Directory.Exists(((ConfigDirectoryAccount)created.Account).Directory), "an account is created in the suggested folder");
            locked.Dispose();
            root.Delete(recursive: true);
        }
        catch
        {
            Console.WriteLine("Finder test folder kept: " + root.FullName);
            throw;
        }
    }

    private static string[] Snapshot(string folder) =>
        [.. Directory.EnumerateFileSystemEntries(folder, "*", SearchOption.AllDirectories)
            .Select(path => $"{path} {File.GetLastWriteTimeUtc(path):O}").Order(StringComparer.Ordinal)];

    // Links need a privilege or developer mode.
    private static void LinkOrSkip(string path, string target)
    {
        try { Directory.CreateSymbolicLink(path, target); }
        catch (IOException) { Console.WriteLine("SKIP linked account folder: Windows does not allow links here"); }
    }
}
