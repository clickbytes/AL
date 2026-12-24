using System.Diagnostics;
using static AL.Agents.Tests.Checks;

namespace AL.Agents.Tests;

internal static class ProfileChecks
{
    internal static void Run()
    {
        var root = Path.GetFullPath(Path.Combine(Path.GetTempPath(), "al-agent-profiles-" + Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(root);
        try
        {
            Operations(Sub(root, "operations"));
            Order(Sub(root, "order"));
            Duplicates(Sub(root, "duplicates"));
            Directories(Sub(root, "directories"));
            UnreadableFiles(Sub(root, "unreadable"));
            UnknownAdapter(Sub(root, "adapter"));
            ConcurrentWriters(Sub(root, "concurrent"));
        }
        catch
        {
            Console.Error.WriteLine($"Profile test files kept in {root}");
            throw;
        }
        Directory.Delete(root, recursive: true);
    }

    private static void Operations(string root)
    {
        var path = Path.Combine(root, "data", "profiles.json");
        var store = new AgentProfileStore(path);
        Check(store.List().Count == 0 && store.Find(Guid.NewGuid()) is null && !File.Exists(path), "missing file is empty");

        var existing = Sub(root, "existing");
        var marker = Path.Combine(existing, "marker");
        File.WriteAllText(marker, "kept");
        var attached = store.Attach("  Work  ", "claude", existing.Replace('\\', '/') + "/");
        Check(attached is { Name: "Work", AdapterId: "claude" } && attached.Account == new ConfigDirectoryAccount(existing),
            "attach saves a trimmed name and one spelling of the folder");

        var fresh = Path.Combine(root, "accounts", "fresh");
        var created = store.CreateNew("Home", "codex", fresh);
        Check(Directory.Exists(fresh) && !Directory.EnumerateFileSystemEntries(fresh).Any(), "new folder is empty");

        var restarted = new AgentProfileStore(path);
        Check(restarted.List().SequenceEqual([attached, created]) && restarted.Find(created.Id) == created,
            "profiles survive a new store");
        Check(File.ReadAllText(path).Contains("\"kind\": \"configDirectory\""), "account kind is explicit");

        var renamed = restarted.Rename(attached, " Client ");
        Check(renamed == attached with { Name = "Client" } && store.Find(attached.Id) == renamed, "rename");
        var bytes = File.ReadAllBytes(path);
        Refuses<InvalidOperationException>(() => store.Rename(attached, "Other"), "stale rename");
        Refuses<InvalidOperationException>(() => store.Remove(attached), "stale removal");
        Refuses<InvalidOperationException>(() => store.Move(attached, 1), "stale move");
        Check(File.ReadAllBytes(path).SequenceEqual(bytes), "stale changes write nothing");

        Check(store.Remove(renamed) && !store.Remove(renamed) && store.List().SequenceEqual([created]), "remove");
        Check(File.ReadAllText(marker) == "kept", "removing keeps the folder and its files");
        Refuses<InvalidOperationException>(() => store.Rename(renamed, "Gone"), "rename of a removed profile");
        Refuses<ArgumentException>(() => _ = new AgentProfileStore("profiles.json"), "relative store path");
    }

    // The first account of an agent is its default one, so the order is part of what is saved.
    private static void Order(string root)
    {
        var path = Path.Combine(root, "profiles.json");
        var store = new AgentProfileStore(path);
        var one = store.Attach("One", "claude", Sub(root, "one"));
        var other = store.Attach("Other", "codex", Sub(root, "other"));
        var two = store.Attach("Two", "claude", Sub(root, "two"));
        var three = store.Attach("Three", "claude", Sub(root, "three"));
        string Names() => string.Join(' ', new AgentProfileStore(path).List().Select(profile => profile.Name));

        Check(store.Move(three, -2) && Names() == "Three Other One Two", "a new default, other agents keep their places");
        Check(store.Move(three, 1) && Names() == "One Other Three Two", "move down within the agent");
        Check(store.Move(two, int.MinValue) && Names() == "Two Other One Three", "a move stops at the start");
        Check(store.Move(two, int.MaxValue) && Names() == "One Other Three Two", "a move stops at the end");
        var bytes = File.ReadAllBytes(path);
        Check(!store.Move(one, -1) && !store.Move(two, 1) && !store.Move(other, 1) && File.ReadAllBytes(path).SequenceEqual(bytes),
            "a move without a place writes nothing");
        Check(store.Remove(one) && Names() == "Other Three Two", "after removal the next account of the agent is first");
        Refuses<InvalidOperationException>(() => store.Move(one, 1), "move of a removed profile");
    }

    private static void Duplicates(string root)
    {
        var path = Path.Combine(root, "profiles.json");
        var store = new AgentProfileStore(path);
        var first = Sub(root, "first");
        var second = Sub(root, "second");
        var profile = store.Attach("Work", "claude", first);
        foreach (var spelling in (string[])[first, first.ToUpperInvariant(), first + @"\", first.Replace('\\', '/')])
        {
            Refuses<InvalidOperationException>(() => store.Attach("Next", "claude", spelling), $"same folder '{spelling}'");
            Refuses<InvalidOperationException>(() => store.CreateNew("Next", "claude", spelling), $"same new folder '{spelling}'");
        }
        Refuses<InvalidOperationException>(() => store.Attach(" work", "claude", second), "same name");
        store.Attach("Work", "codex", first);
        var other = store.Attach("Other", "claude", second);
        Refuses<InvalidOperationException>(() => store.Rename(other, "WORK"), "rename to a used name");
        Check(store.Rename(profile, "work").Name == "work", "a profile may change the case of its own name");

        var missing = Path.Combine(root, "never");
        Refuses<InvalidOperationException>(() => store.CreateNew("Other", "claude", missing), "new folder, used name");
        foreach (var name in (string[])["", "   ", "a\tb", new string('n', 65)])
            Refuses<ArgumentException>(() => store.CreateNew(name, "claude", missing), $"name '{name}'");
        Refuses<ArgumentException>(() => store.CreateNew("New", "unknown", missing), "unknown agent");
        Check(!Directory.Exists(missing) && store.List().Count == 3, "refusals create nothing");
        store.Attach(new string('n', 64), "claude", Sub(root, "third"));
    }

    private static void Directories(string root)
    {
        var path = Path.Combine(root, "profiles.json");
        var store = new AgentProfileStore(path);
        var target = Sub(root, "target");
        Sub(target, "inside");
        var file = Path.Combine(root, "file");
        File.WriteAllText(file, "");
        var junction = Path.Combine(root, "junction");
        using (var link = Process.Start(new ProcessStartInfo("cmd", ["/c", "mklink", "/J", junction, target])
            { RedirectStandardOutput = true, UseShellExecute = false })!)
        {
            link.StandardOutput.ReadToEnd();
            link.WaitForExit();
            Check(link.ExitCode == 0, "junction was not created");
        }

        var unused = Enumerable.Range('A', 26).Select(letter => (char)letter)
            .First(letter => new DriveInfo($"{letter}:\\").DriveType != DriveType.Fixed);
        foreach (var refused in (string[])["relative", @"\\server\share\folder", $@"{unused}:\folder", root[..3], file,
            Path.Combine(root, "missing"), junction, Path.Combine(junction, "inside"), target + @"\..\target", target + "."])
        {
            Refuses<ArgumentException>(() => store.Attach("Refused", "claude", refused), $"attach '{refused}'");
            Check(!AgentProfileDirectory.IsAvailable(refused), $"available '{refused}'");
        }

        foreach (var refused in (string[])[target, file, junction, Path.Combine(junction, "new"), Path.Combine(file, "new"),
            $@"{unused}:\folder", Path.Combine(root, new string('a', 300))])
            Refuses<ArgumentException>(() => store.CreateNew("Refused", "claude", refused), $"create '{refused}'");
        Check(!Directory.Exists(Path.Combine(target, "new")) && store.List().Count == 0, "no profile and no folder");
        Check(AgentProfileDirectory.IsAvailable(target), "a plain folder is available");

        // A document that cannot be replaced must not leave the new folder behind.
        store.Attach("Kept", "claude", target);
        var orphan = Path.Combine(root, "orphan");
        File.SetAttributes(path, FileAttributes.ReadOnly);
        try { Refuses<UnauthorizedAccessException>(() => store.CreateNew("Lost", "claude", orphan), "read-only file"); }
        finally { File.SetAttributes(path, FileAttributes.Normal); }
        Check(!Directory.Exists(orphan) && store.List().Count == 1, "a failed save leaves nothing");
        Check(Directory.GetFiles(root, "*.tmp").Length == 0, "no temporary files");
        Directory.Delete(junction);
    }

    private static void UnreadableFiles(string root)
    {
        var path = Path.Combine(root, "profiles.json");
        var store = new AgentProfileStore(path);
        var folder = Sub(root, "folder");
        var id = Guid.NewGuid();
        string Entry(string name, string account) =>
            $$"""{"id":"{{id}}","name":"{{name}}","adapterId":"claude","account":{{account}}}""";
        string Document(params string[] entries) => $$"""{"version":1,"profiles":[{{string.Join(',', entries)}}]}""";
        const string account = """{"kind":"configDirectory","directory":"C:\\profiles\\work"}""";
        var expected = new AgentProfile(id, "Work", "claude", new ConfigDirectoryAccount(@"C:\profiles\work"));

        void Unreadable<T>(string content) where T : Exception
        {
            File.WriteAllText(path, content);
            var bytes = File.ReadAllBytes(path);
            Refuses<T>(() => store.List(), $"list {content}");
            Refuses<T>(() => store.Find(id), $"find {content}");
            Refuses<T>(() => store.Attach("New", "claude", folder), $"attach {content}");
            var orphan = Path.Combine(root, "orphan");
            Refuses<T>(() => store.CreateNew("New", "claude", orphan), $"create {content}");
            Refuses<T>(() => store.Rename(expected, "New"), $"rename {content}");
            Refuses<T>(() => store.Remove(expected), $"remove {content}");
            Check(!Directory.Exists(orphan) && File.ReadAllBytes(path).SequenceEqual(bytes), $"unchanged {content}");
        }

        foreach (var damaged in (string[])["", "{", "[]", "{}", """{"version":"1","profiles":[]}""", """{"version":1}""",
            """{"version":1,"profiles":null}""", Document("null"), Document(Entry("Work", "null")),
            Document(Entry("Work", """{"kind":"configDirectory"}""")),
            Document(Entry("Work", """{"kind":"configDirectory","directory":"relative"}""")),
            Document(Entry(" Work", account)), Document(Entry("Work", account), Entry("Next", account)),
            """{"version":1,"profiles":[],"extra":true}""", """{"version":1,"version":1,"profiles":[]}""",
            new string(' ', 1024 * 1024) + Document()])
            Unreadable<InvalidDataException>(damaged);
        Unreadable<NotSupportedException>("""{"version":2,"accounts":{}}""");
        Unreadable<NotSupportedException>(Document(Entry("Work", """{"kind":"apiKey","reference":"name"}""")));

        File.WriteAllText(path, Document(Entry("Work", account)));
        Check(store.Find(id) == expected, "a handwritten document is read");
    }

    private static void UnknownAdapter(string root)
    {
        var path = Path.Combine(root, "profiles.json");
        var folder = Sub(root, "folder");
        var newer = new AgentProfileStore(path, new AgentCatalog([new SampleAdapter()]));
        var profile = newer.Attach("Later", "sample", folder);
        var bytes = File.ReadAllBytes(path);

        var store = new AgentProfileStore(path);
        Check(store.List().SequenceEqual([profile]) && store.Find(profile.Id) == profile, "unknown agent is listed");
        Refuses<ArgumentException>(() => store.Attach("More", "sample", Sub(root, "more")), "unknown agent is not added");
        Check(File.ReadAllBytes(path).SequenceEqual(bytes), "unknown agent leaves the file unchanged");
        var added = store.Attach("Now", "claude", folder);
        Check(store.List().SequenceEqual([profile, added]), "unknown agent is kept on save");
    }

    private static void ConcurrentWriters(string root)
    {
        const int each = 20;
        var path = Path.Combine(root, "profiles.json");
        Task Write(string adapter) => Task.Run(() =>
        {
            var store = new AgentProfileStore(path);
            for (var index = 0; index < each; index++)
                store.CreateNew($"Profile {index}", adapter, Path.Combine(root, adapter, $"{index}"));
        });
        Task[] writers = [Write("claude"), Write("codex")];
        var reader = new AgentProfileStore(path);
        while (!Task.WhenAll(writers).IsCompleted) reader.List();
        Task.WaitAll(writers);
        Check(reader.List().Count == 2 * each, "concurrent writers lose no profile");
    }

    private static string Sub(string parent, string name) =>
        Directory.CreateDirectory(Path.Combine(parent, name)).FullName;
}
