using AL.Agents;
using AL.Desktop;
using Avalonia.Controls;
using Avalonia.Threading;
using static AgentAccountsPageDriver;

/// <summary>The accounts page with stand-ins for the agent programs: one run over one window and one profile file.</summary>
internal static class AgentAccountsPageChecks
{
    internal static void Run(Action<Window, double> setScaling)
    {
        var file = AgentProfileLocation.Resolve();
        if (!file.StartsWith(Path.GetTempPath(), StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("The accounts page test requires an isolated profile file.");
        var root = Directory.CreateTempSubdirectory("al-accounts-page-");
        var previous = SynchronizationContext.Current;
        // Store calls finish on another thread; their results must return to the UI thread.
        SynchronizationContext.SetSynchronizationContext(new AvaloniaSynchronizationContext());
        var remembered = AgentStatusSources.FindRemembered;
        var status = AgentStatusSources.CheckStatus;
        var search = AgentDiscovery.Search;
        var settings = AgentSignInChecks.ReadSettings;
        AgentStandIns.Install();
        using var trace = FocusChanges = new FocusTrace();
        // Stand-ins for the managed settings, so that those of this computer are never read.
        var machine = new AgentMachineSettings(Path.Combine(root.FullName, "machine"),
            (hive, _, _) => hive == AgentRegistryHive.LocalMachine ? """{"forceLoginOrgUUID":"never-shown"}""" : null);
        AgentSignInChecks.ReadSettings = (adapter, account) => AgentLoginSettings.Read(adapter, account, machine);
        // A stand-in for the Codex program: it can be fingerprinted and approved, and nothing starts it.
        var tools = Directory.CreateDirectory(Path.Combine(root.FullName, "tools")).FullName;
        var tool = Path.Combine(tools, "codex.exe");
        File.Copy(Environment.ProcessPath!, tool);
        var offered = Directory.CreateDirectory(Path.Combine(root.FullName, "offered-folder-with-a-long-name-0123456789-abcdefghij")).FullName;
        AgentDiscovery.Search = (_, known) => FirstUse?.Invoke(known) ?? new(
            known.Any(profile => ((ConfigDirectoryAccount)profile.Account).Directory == offered) ? []
                : [new("codex", offered, "Offered", true)],
            [new("claude", "Claude Code", Path.Combine(offered, "claude.exe")), new("codex", "Codex", null)]);
        var window = new TerminalWindow(true)
        {
            Width = 900, Height = 580, StartLookup = adapter => NoProgram ? null : AgentExecutables.ForAdapter(adapter, tool)
        };
        try
        {
            var longName = "Contoso delivery account with a very long name 0123456789 abcdef";
            var deep = Directory.CreateDirectory(Path.Combine(root.FullName,
                "a-rather-long-folder-name-without-any-space-at-all-0123456789", "another-long-segment-of-the-path-0123456789")).FullName;
            var gone = Directory.CreateDirectory(Path.Combine(root.FullName, "gone")).FullName;
            File.WriteAllText(Path.Combine(deep, "settings.json"),
                """{"apiKeyHelper":"never-shown","env":{"ANTHROPIC_API_KEY":"never-shown","CLAUDE_CODE_USE_BEDROCK":"1"}}""");
            var store = new AgentProfileStore(file);
            store.Attach(longName, "claude", deep);
            store.Attach("Missing", "codex", gone);
            Directory.Delete(gone);

            window.Show();
            var page = OpenPage(window);
            AgentAccountsLayoutChecks.CheckLayout(window, page, setScaling);
            AgentAccountsKeyboardChecks.CheckKeyboard(window, page, root.FullName);
            AgentAccountsSignInChecks.CheckSignIn(window, page);
            AgentAccountsOrderChecks.CheckOrder(window, page);
            AgentAccountsDiscoveryChecks.CheckDiscovery(window, page);
            AgentAccountsReloadChecks.CheckHiddenPage(window, page);
            AgentAccountsReloadChecks.CheckUnusableFile(window, file);
            AgentAccountsLayoutChecks.Capture(window, page, setScaling);
            foreach (var profile in store.List()) store.Remove(profile);
            AgentAccountsDiscoveryChecks.CheckFirstUse(window, page, root.FullName);
            foreach (var profile in store.List()) store.Remove(profile);
            AgentAccountsStateChecks.CheckStates(window, page, root.FullName, tool, setScaling);
            foreach (var profile in store.List()) store.Remove(profile);
            window.Close();
            root.Delete(recursive: true);
        }
        catch
        {
            window.Close();
            Console.WriteLine($"Accounts page test files kept: {root.FullName} and {file}");
            throw;
        }
        finally
        {
            AgentStatusSources.FindRemembered = remembered;
            AgentStatusSources.CheckStatus = status;
            AgentDiscovery.Search = search;
            AgentSignInChecks.ReadSettings = settings;
            FirstUse = null;
            SynchronizationContext.SetSynchronizationContext(previous);
        }
        Console.WriteLine("PASS agent accounts page at 100%, 150% and 200%, keyboard, names and unusable file");
    }
}
