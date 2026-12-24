using System.Diagnostics;
using AL.Agents;
using AL.Desktop;

/// <summary>
/// Keeps the computer out of the pictures: no agent, tool or Git installation of its user is looked for, and the
/// accounts of the tour live under <c>TEMP</c>.
/// </summary>
internal sealed class TourComputer
{
    internal string Root { get; } = Path.Combine(Path.GetTempPath(), "al-view-tour");

    /// <summary>The account of the agent pane.</summary>
    internal Guid Account { get; private set; }

    internal TourComputer()
    {
        if (Directory.Exists(Root)) Directory.Delete(Root, recursive: true);
        Directory.CreateDirectory(Root);
        // The tool discovery of this process finds nothing.
        Environment.SetEnvironmentVariable("PATH", "");
        AgentStandIns.Install();
        AgentDiscovery.Search = (_, _) => new([], [new("claude", "Claude Code", null), new("codex", "Codex", null)]);
        var machine = new AgentMachineSettings(Path.Combine(Root, "machine"), (_, _, _) => null);
        AgentSignInChecks.ReadSettings = (adapter, account) => AgentLoginSettings.Read(adapter, account, machine);
    }

    internal void Isolate(TerminalWindow window) => window.PerUserShell = new PerUserGitBash("", _ => false);

    internal void AddAccounts()
    {
        var store = new AgentProfileStore(AgentProfileLocation.Resolve());
        Account = store.Attach("Work", "claude", Folder("claude-work")).Id;
        store.Attach("Personal", "codex", Folder("codex-personal"));
        var reload = AgentAccounts.Shared.ReloadAsync();
        var watch = Stopwatch.StartNew();
        while (!reload.IsCompleted && watch.Elapsed < TimeSpan.FromSeconds(6))
        {
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            Thread.Sleep(5);
        }
        string Folder(string name) => Directory.CreateDirectory(Path.Combine(Root, name)).FullName;
    }

    /// <summary>Call after a tour without a skipped view.</summary>
    internal void Remove()
    {
        RunData.Remove();
        Directory.Delete(Root, recursive: true);
        var profiles = new FileInfo(AgentProfileLocation.Resolve());
        if (profiles.Exists) profiles.Delete();
    }
}
