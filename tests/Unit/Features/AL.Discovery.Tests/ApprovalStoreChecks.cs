using AL.Discovery;
using static Fixture;

internal static class ApprovalStoreChecks
{
    internal static void Run()
    {
        if (!OperatingSystem.IsWindows()) return;
        Fixture.Run("al-approvals-", root =>
        {
            CheckChanges(root);
            CheckUnreadableFiles(root);
        });
        Console.WriteLine("PASS remembered approvals, changed identity and damaged approval files");
    }

    private static CliApprovalSnapshot Snapshot(string path) =>
        CliDiscovery.PrepareApproval(CliDiscovery.ManualCandidate("codex", path)!, [], [])!;

    private static void CheckChanges(string root)
    {
        var executable = Native(Path.Combine(root, "tools", "codex.exe"));
        var file = Path.Combine(root, "data", "cli-approvals.json");
        var store = new CliApprovalStore(file);
        var first = Snapshot(executable);
        Check(store.Compare(first) is { Change: CliApprovalChange.New, Previous: null, Store: CliApprovalStoreState.Ready } &&
            !File.Exists(file), "comparing saves nothing");
        Check(store.Remember(first) == CliApprovalStoreState.Ready, "save");
        Check(new CliApprovalStore(file).Compare(first) is { Change: CliApprovalChange.Unchanged } unchanged &&
            unchanged.Previous == first.Identity, "unchanged after reload");

        using (var stream = File.Open(executable, FileMode.Open, FileAccess.ReadWrite))
        {
            stream.Position = stream.Length - 1;
            var last = stream.ReadByte();
            stream.Position--;
            stream.WriteByte((byte)(last ^ 1));
        }
        File.SetLastWriteTimeUtc(executable, first.Identity.LastWriteUtc);
        var second = Snapshot(executable);
        Check(second.Identity.Size == first.Identity.Size && second.Identity.LastWriteUtc == first.Identity.LastWriteUtc,
            "fixture keeps size and time");
        var saved = File.ReadAllText(file);
        for (var attempt = 0; attempt < 2; attempt++)
            Check(store.Compare(second) is { Change: CliApprovalChange.Changed } changed && changed.Previous == first.Identity,
                "changed content stays changed until a new decision");
        Check(File.ReadAllText(file) == saved && CliDiscovery.Approve(first, [], []) is null, "old decision does not cover it");

        var other = Snapshot(Native(Path.Combine(root, "other", "codex.exe")));
        store.Remember(other);
        store.Remember(second);
        Check(store.Compare(second).Change == CliApprovalChange.Unchanged &&
            store.Compare(other).Change == CliApprovalChange.Unchanged, "one entry per path");
        Check(Directory.GetFiles(Path.GetDirectoryName(file)!, "*.tmp").Length == 0, "no temporary file left");
    }

    private static void CheckUnreadableFiles(string root)
    {
        var snapshot = Snapshot(Native(Path.Combine(root, "damaged", "codex.exe")));
        var file = Path.Combine(root, "damaged", "cli-approvals.json");
        var store = new CliApprovalStore(file);
        foreach (var (text, state) in ((string, CliApprovalStoreState)[])
        [
            ("", CliApprovalStoreState.Damaged),
            ("{", CliApprovalStoreState.Damaged),
            ("[]", CliApprovalStoreState.Damaged),
            ("""{"Version":1}""", CliApprovalStoreState.Damaged),
            ("""{"Version":1,"Approvals":[null]}""", CliApprovalStoreState.Damaged),
            ("""{"Version":1,"Version":1,"Approvals":[]}""", CliApprovalStoreState.Damaged),
            ("""{"Version":1,"Approvals":[],"Extra":true}""", CliApprovalStoreState.Damaged),
            ("""{"Version":1,"Approvals":[{"ProviderId":"codex"}]}""", CliApprovalStoreState.Damaged),
            ("""{"Version":2,"Approvals":[]}""", CliApprovalStoreState.Unsupported)
        ])
        {
            File.WriteAllText(file, text);
            var comparison = store.Compare(snapshot);
            Check(comparison is { Change: CliApprovalChange.New, Previous: null } && comparison.Store == state,
                $"nothing approved: {text}");
            Check(store.Remember(snapshot) == state && File.ReadAllText(file) == text, $"not replaced: {text}");
        }
    }
}
