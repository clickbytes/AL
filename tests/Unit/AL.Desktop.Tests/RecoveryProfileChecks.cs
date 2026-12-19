using AL.Desktop;
using AL.Discovery;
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
            CheckProviderPickers(folder.FullName, profile, id);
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

    private static void CheckProviderPickers(string root, SessionRecoveryProfile profile, Guid id)
    {
        var picker = profile with { Reference = "" };
        if (SessionRecoveryProfile.Decode(id, picker.Protect(id)!) != picker ||
            !picker.Arguments().SequenceEqual(["resume"]) ||
            !(picker with { Tool = "claude" }).Arguments().SequenceEqual(["--resume"]))
            throw new InvalidOperationException("Provider picker requires explicit resume with no prompt.");

        File.WriteAllText(Path.Combine(root, "codex.cmd"), "exit /b 1");
        var wrappers = CliDiscovery.Scan([root], [".cmd"]);
        if (RecoveryExecutable.Resolve("codex", wrappers) is not null)
            throw new InvalidOperationException("Script wrapper accepted.");
        var bin = Directory.CreateDirectory(Path.Combine(root,
            @"node_modules\@openai\codex\node_modules\@openai\codex-win32-x64\vendor\x86_64-pc-windows-msvc\bin"));
        var native = Path.Combine(bin.FullName, "codex.exe");
        File.Copy(Environment.ProcessPath!, native);
        var candidate = RecoveryExecutable.Resolve("codex", wrappers);
        if (candidate?.FullPath != native || RecoveryExecutable.Resolve("claude", wrappers) is not null ||
            CliDiscovery.PrepareApproval(candidate, [], []) is not { } review)
            throw new InvalidOperationException("Native npm Codex resolution.");
        File.AppendAllText(native, "changed");
        if (CliDiscovery.Approve(review, [], []) is not null)
            throw new InvalidOperationException("Swapped executable approved.");
        File.Copy(Environment.ProcessPath!, Path.Combine(root, "codex.exe"));
        if (RecoveryExecutable.Resolve("codex", CliDiscovery.Scan([root], [".cmd", ".exe"]))?.Source != CliSource.Path)
            throw new InvalidOperationException("Prefer native PATH entry.");
        Console.WriteLine("PASS provider pickers, npm native resolution, wrapper refusal and executable change");
    }
}
