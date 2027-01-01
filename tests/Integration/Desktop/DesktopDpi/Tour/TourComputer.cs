using AL.Agents;
using AL.Desktop;
using AL.Discovery;
using Avalonia.Controls;
using Avalonia.VisualTree;

/// <summary>
/// Keeps the computer out of the pictures: no agent, tool or Git installation of its user is looked for, and the
/// accounts of the tour live in a folder of this run under <c>TEMP</c>, which the pictures call <c>&lt;data&gt;</c>.
/// </summary>
internal sealed class TourComputer
{
    private const string Shown = "<data>";

    /// <summary>Where a run with this <c>TEMP</c> keeps its data.</summary>
    internal static string Folder => Path.Combine(Path.GetTempPath(),
        "al-view-tour-" + Guid.Parse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE")!).ToString("N"));

    internal string Root { get; } = Folder;

    /// <summary>The account of the agent pane.</summary>
    internal Guid Account { get; private set; }

    internal TourComputer()
    {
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
        Account = store.Attach("Work", "claude", Data("claude-work")).Id;
        store.Attach("Personal", "codex", Data("codex-personal"));
        var reload = TestApplication.Services.Accounts.ReloadAsync();
        TourCapture.Until(() => reload.IsCompleted, "The accounts were not read.");
        if (!reload.GetAwaiter().GetResult()) throw new InvalidOperationException("The accounts file cannot be read.");
    }

    /// <summary>A folder of the tour's data, created on first use.</summary>
    internal string Data(string name) => Directory.CreateDirectory(Path.Combine(Root, name)).FullName;

    /// <summary>The text as pictures and tables show it, the same for every run and without the folder of a person.</summary>
    internal string Hide(string text) => text.Replace(Root, Shown, StringComparison.OrdinalIgnoreCase);

    internal void Hide(Window window)
    {
        foreach (var visual in window.GetVisualDescendants())
        {
            if (visual is TextBlock { Text: { } text } block && Hide(text) is var shown && shown != text) block.Text = shown;
            if (visual is TextBox { Text: { } typed } box && Hide(typed) is var hidden && hidden != typed) box.Text = hidden;
        }
    }

    /// <summary>Call after a tour without a skipped view.</summary>
    internal void Remove()
    {
        RunData.Remove();
        Directory.Delete(Root, recursive: true);
    }

    /// <summary>The folders that a failed tour leaves for a look.</summary>
    internal IEnumerable<string> Kept() => RunData.Existing().Prepend(Root);
}
