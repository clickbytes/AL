using AL.Agents;
using AL.Desktop;
using AL.Discovery;

internal static class AgentExecutableLookupChecks
{
    private static readonly IAgentAdapter Claude = AgentCatalog.BuiltIn.Find("claude")!;

    internal static async Task RunAsync()
    {
        var root = Directory.CreateTempSubdirectory("al-agent-lookup-");
        try
        {
            await CheckChosenAsync(Path.Combine(root.FullName, "chosen"));
            await CheckPackagedAsync(Path.Combine(root.FullName, "packaged"));
            CheckForeignEntries(Path.Combine(root.FullName, "foreign"));
            root.Delete(recursive: true);
        }
        catch
        {
            Console.WriteLine("Agent lookup test folder kept: " + root.FullName);
            throw;
        }
        Console.WriteLine("PASS agent executables chosen outside PATH: order, changes and refused entries");
    }

    private static async Task CheckChosenAsync(string root)
    {
        var onPath = Path.Combine(root, "on path");
        var older = Native(Path.Combine(root, "older", "claude.exe"));
        var newer = Native(Path.Combine(root, "newer", "claude.exe"));
        var file = Path.Combine(root, "approvals.json");
        var store = new RememberedApprovals(new CliApprovalStore(file));
        CliCandidate? Find() => AgentExecutables.Find(Claude, [onPath], [".EXE"], () => store);
        Task<RememberedApproval> Lookup() =>
            AgentApprovals.FindRememberedAsync(Claude, [onPath], [".EXE"], () => store, default);
        async Task<CliApproval?> Remembered() => (await Lookup()).Approval;

        Expect(Find() is null && await Remembered() is null, "Nothing is approved yet.");
        await ApproveAsync(store, older);
        await ApproveAsync(store, newer);
        Expect(Find() is { Source: CliSource.Manual } found && found.FullPath == newer, "The newest chosen file.");
        Expect((await Remembered())?.Candidate.FullPath == newer, "An unchanged file needs no question.");

        var path = Native(Path.Combine(onPath, "claude.exe"));
        Expect(Find() is { Source: CliSource.Path } preferred && preferred.FullPath == path, "PATH is preferred.");
        Expect(await Remembered() is null, "The file on PATH is new, whatever else was approved.");
        File.Delete(path);

        File.SetLastWriteTimeUtc(newer, DateTime.UtcNow.AddDays(-1));
        var changed = CliDiscovery.PrepareApproval(Find()!, [], [])!;
        Expect(changed.Candidate.FullPath == newer &&
            (await store.CompareAsync(changed)).Change == CliApprovalChange.Changed &&
            await Lookup() is { Approval: null, Changed: true },
            "A changed file is offered for a new review only.");

        File.Delete(newer);
        Expect(Find()?.FullPath == older, "A deleted file is not offered.");
        var saved = File.ReadAllText(file);
        File.WriteAllText(file, saved[..^1]);
        Expect(Find() is null && await Remembered() is null && File.ReadAllText(file) == saved[..^1],
            "A damaged file approves nothing and stays.");
        File.WriteAllText(file, saved);
        File.Delete(older);
        Expect(Find() is null && await Remembered() is null, "No approved file is left.");
    }

    private static async Task CheckPackagedAsync(string root)
    {
        var codex = AgentCatalog.BuiltIn.Find("codex")!;
        var native = Native(Path.Combine(root, codex.PackagedExecutables[0]));
        var wrapper = Path.Combine(root, "codex.cmd");
        File.WriteAllText(wrapper, "@exit /b 1\r\n");
        var store = new RememberedApprovals(new CliApprovalStore(Path.Combine(root, "approvals.json")));
        await ApproveAsync(store, wrapper, codex);
        Expect(AgentExecutables.Find(codex, [], [], () => store)?.FullPath == native &&
            (await AgentApprovals.FindRememberedAsync(codex, [], [], () => store, default)).Approval?.Candidate.FullPath == native,
            "A packaged executable is remembered by its native file.");

        // The CLI picker describes the same file on its own. Its approval must not take the file from the agent.
        var picked = AgentExecutables.Chosen(native)!;
        await store.ReviewAsync(CliDiscovery.PrepareApproval(picked, [], [])!,
            _ => Task.FromResult<CliLaunchInput?>(new(Environment.CurrentDirectory, [])),
            message => throw new InvalidOperationException(message));
        Expect(picked.ProviderId == codex.Id && AgentExecutables.Find(codex, [], [], () => store)?.FullPath == native,
            "A file approved in the CLI picker stays known to its agent.");
        Expect(AgentExecutables.Chosen(Native(Path.Combine(root, "other.exe")))?.ProviderId == "generic", "Another tool.");
    }

    // The approval file is data: an entry is used only when the agent could have been given that file by hand.
    private static void CheckForeignEntries(string root)
    {
        var own = Native(Path.Combine(root, "claude.exe"));
        var other = Native(Path.Combine(root, "codex.exe"));
        var store = new CliApprovalStore(Path.Combine(root, "approvals.json"));
        void Save(string provider, string path) => store.Remember(new(new(provider, provider, path, CliSource.Manual,
            null, null, CliFileKind.NativeExecutable), new(1, DateTime.UtcNow, new string('0', 64))));
        CliCandidate? Find() => AgentExecutables.Find(Claude, [], [], () => new RememberedApprovals(store));

        Save("codex", own);
        Expect(Find() is null, "An entry of another provider.");
        Save("claude", other);
        Save("claude", @"\\al-tests.invalid\share\claude.exe");
        Expect(Find() is null, "A file name of another tool and a network path.");
    }

    private static async Task ApproveAsync(RememberedApprovals store, string chosen, IAgentAdapter? adapter = null)
    {
        var snapshot = CliDiscovery.PrepareApproval(AgentExecutables.ForAdapter(adapter ?? Claude, chosen)!, [], [])!;
        await store.ReviewAsync(snapshot, _ => Task.FromResult<CliLaunchInput?>(new(Environment.CurrentDirectory, [])),
            message => throw new InvalidOperationException(message));
    }

    private static string Native(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.Copy(Environment.ProcessPath!, path);
        return path;
    }

    private static void Expect(bool success, string message)
    {
        if (!success) throw new InvalidOperationException(message);
    }
}
