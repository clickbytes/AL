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
}
