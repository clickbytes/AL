using System.Reflection;
using AL.Commands;
using AL.Desktop;
using AL.Session.Contracts;

/// <summary>The sources of a real window: no command twice, and one for every shortcut and console action.</summary>
internal static class CommandRegistryViewChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;

    internal static void Run()
    {
        var window = new TerminalWindow(true) { Width = 1080, Height = 670 };
        try
        {
            window.Show();
            ConnectedFixture.StopResizing(window);
            VisualConsistencyChecks.Flush(window);
            CheckSources(window, "a window without a screen");

            var primary = new SessionInfo(Guid.NewGuid(), "pwsh", 12000, 1, 1, true, false);
            var other = primary with { Id = Guid.NewGuid(), ProcessId = 12001 };
            var frame = new TerminalFrame(7, 90, 8, 0, 3, true, false, false, [new(0, 0, "ready", 0, 0)], []);
            ConnectedFixture.SetCurrent(window.Controller, primary);
            window.RefreshInventory([primary, other], primary, connected: true);
            ConnectedFixture.ShowSplit(window, primary, other, frame);
            VisualConsistencyChecks.Flush(window);
            CheckSources(window, "a split screen");
            Console.WriteLine("PASS commands of a window: one definition each, and one for shortcuts and the console");
        }
        finally { window.Close(); }
    }

    private static void CheckSources(TerminalWindow window, string state)
    {
        var registry = (CommandRegistry)typeof(TerminalWindow).GetProperty("Registry", Members)!.GetValue(window)!;
        var context = (CommandContext)typeof(TerminalWindow).GetMethod("CommandContextNow", Members)!
            .Invoke(window, null)!;
        if (registry.Collisions(context) is { Length: > 0 } twice)
            throw new InvalidOperationException($"Commands listed twice in {state}: {string.Join("; ", twice)}");

        var listed = registry.Commands(context).Select(command => command.Id).ToHashSet();
        var bindings = ShortcutSelection.From(DesktopPreferences.Default);
        var run = ShortcutCatalog.Actions
            .Select(action => action.Default is { } chord
                ? WorkspaceShortcuts.FromEveryPage(bindings, chord.Key, chord.Modifiers) : null)
            .Concat(new[]
            {
                CapabilityRegistry.NewSession, CapabilityRegistry.DetachSession, CapabilityRegistry.EndSession
            }.Select(WorkspaceActionIds.CommandOf))
            .OfType<string>().ToArray();
        if (run.FirstOrDefault(id => !listed.Contains(id)) is { } missing)
            throw new InvalidOperationException($"A shortcut or the console runs {missing}, which {state} does not list.");
    }
}
