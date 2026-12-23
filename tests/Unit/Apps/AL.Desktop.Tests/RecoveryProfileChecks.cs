using AL.Desktop;
using AL.Session.Contracts;
using AL.Workspaces;

internal static class RecoveryProfileChecks
{
    internal static void Run()
    {
        if (!OperatingSystem.IsWindows()) return;
        var folder = Directory.CreateTempSubdirectory("al recovery ");
        try
        {
            var id = Guid.NewGuid();
            var other = Guid.NewGuid();
            var store = new WorkspaceRecoveryStore(Path.Combine(folder.FullName, "recovery.db"));
            var reference = Guid.NewGuid().ToString();
            var profile = new SessionRecoveryProfile(folder.FullName, "codex", reference);
            CheckProviderPickers(profile, id);
            CheckFormats(profile, id);
            store.Save(id, profile.Protect(id), "First");
            var payload = store.Load(id) ?? throw new InvalidOperationException("Missing protected settings");
            if (store.Load(other) is not null || SessionRecoveryProfile.Decode(id, payload) != profile ||
                !profile.Arguments().SequenceEqual(["resume", reference]) ||
                !(profile with { Tool = "claude" }).Arguments().SequenceEqual(["--resume", reference]) ||
                !(profile with { Tool = "ssh", Reference = "dev-a.local" }).Arguments().SequenceEqual(["dev-a.local"]))
                throw new InvalidOperationException("Recovery tool argument or round trip");
            try { SessionRecoveryProfile.Decode(other, payload); throw new InvalidOperationException("Cross-session copy accepted"); }
            catch (InvalidDataException) { }
            foreach (var invalid in new[] { profile with { Tool = "other" }, profile with { Reference = "not-a-uuid" },
                         profile with { Tool = "ssh", Reference = "-V" }, profile with { Tool = "ssh", Reference = "host command" },
                         profile with { Tool = "ssh", Reference = "" }, profile with { Reference = "--last" },
                         profile with { Tool = "claude", Reference = "--continue" },
                         profile with { Folder = "relative" }, profile with { Folder = @"\\server\share" } })
            {
                try { invalid.Validate(); throw new InvalidOperationException("Invalid recovery settings accepted"); }
                catch (InvalidDataException) { }
            }
            store.Save(id, null, null);
            if (store.Load(id) is not null) throw new InvalidOperationException("Cleared settings still present");
            Console.WriteLine("PASS protected recovery settings, session isolation, explicit Codex/Claude/SSH arguments and validation");
        }
        finally { folder.Delete(true); }
    }

    private static void CheckProviderPickers(SessionRecoveryProfile profile, Guid id)
    {
        var picker = profile with { Reference = "" };
        if (SessionRecoveryProfile.Decode(id, picker.Protect(id)!) != picker ||
            !picker.Arguments().SequenceEqual(["resume"]) ||
            !(picker with { Tool = "claude" }).Arguments().SequenceEqual(["--resume"]))
            throw new InvalidOperationException("Provider picker requires explicit resume with no prompt.");
        Console.WriteLine("PASS provider pickers");
    }

    private static void CheckFormats(SessionRecoveryProfile profile, Guid id)
    {
        foreach (var tool in new[] { "codex", "claude" })
        {
            var previous = SessionRecoveryProfile.Decode(id, Protected($"AL1\n{id:D}\n{profile.Folder}\n{tool}\n{profile.Reference}"));
            if (previous != profile with { Tool = tool })
                throw new InvalidOperationException("Previous settings must open without an account.");
        }
        var account = profile with { AgentProfileId = Guid.NewGuid() };
        if (SessionRecoveryProfile.Decode(id, account.Protect(id)!) != account)
            throw new InvalidOperationException("Account round trip.");
        var head = $"{id:D}\n{profile.Folder}\n";
        foreach (var invalid in new[]
        {
            $"AL1\n{head}codex\n\n{Guid.NewGuid():D}", $"AL2\n{head}codex\n", $"AL2\n{head}codex\n\nnot-an-id",
            $"AL2\n{head}codex\n\n{Guid.Empty:D}", $"AL2\n{head}ssh\nhost\n{Guid.NewGuid():D}", $"AL3\n{head}codex\n\n"
        })
        {
            try { SessionRecoveryProfile.Decode(id, Protected(invalid)); throw new InvalidOperationException("Invalid format accepted"); }
            catch (InvalidDataException) { }
        }
        try { (account with { Tool = "ssh", Reference = "host" }).Validate(); throw new InvalidOperationException("SSH account accepted"); }
        catch (InvalidDataException) { }
        Console.WriteLine("PASS previous and current recovery formats with accounts");
    }

    private static byte[] Protected(string text) => ArchiveProtection.Transform(System.Text.Encoding.UTF8.GetBytes(text), true);
}
