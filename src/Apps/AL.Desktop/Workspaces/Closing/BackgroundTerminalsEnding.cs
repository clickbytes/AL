namespace AL.Desktop;

/// <summary>Asks once and ends every terminal in background that no other window controls.</summary>
/// <param name="windows">What each open window shows.</param>
/// <param name="openSessions">The sessions with an open window, whose saved layouts are older than the window.</param>
/// <param name="confirm">The question, with its title and text.</param>
/// <param name="closing">Whether the window that asks is closing, which stops the work.</param>
internal sealed class BackgroundTerminalsEnding(SessionController controller,
    Func<IReadOnlyCollection<Func<Guid, bool>>> windows, Func<IReadOnlySet<Guid>> openSessions,
    Func<string, string, Task<bool>> confirm, Func<bool> closing, Action<string, NoticeSeverity> notify,
    AgentPaneTitle titles)
{
    internal async Task RunAsync()
    {
        if (await FindAsync() is not { } found) return;
        if (found.Length == 0)
        {
            notify("No terminals are in background.", NoticeSeverity.Information);
            return;
        }
        var names = string.Join(", ", found.Select(item => item.Name));
        var one = found.Length == 1;
        if (!await confirm($"End {found.Length} {(one ? "terminal" : "terminals")} in background?",
                $"{names} and {(one ? "its" : "their")} child processes will be terminated.") || closing())
        {
            if (!closing()) notify("Nothing was ended.", NoticeSeverity.Information);
            return;
        }
        // A terminal that got a pane while the question was open is no longer in background.
        if (await FindAsync() is not { } current) return;
        var asked = found.Select(item => item.Id).ToHashSet();
        var controlled = new List<string>();
        var failed = new List<string>();
        var ended = 0;
        foreach (var (id, name) in current.Where(item => asked.Contains(item.Id)))
        {
            if (closing()) return;
            switch (await TerminalEnder.EndAsync(controller, id, onlyIfIdle: false))
            {
                case EndResult.Ended: ended++; break;
                case EndResult.Controlled: controlled.Add(name); break;
                case EndResult.Gone: break;
                default: failed.Add(name); break;
            }
        }
        if (closing()) return;
        var problems = new List<string>();
        if (controlled.Count > 0)
            problems.Add($"Skipped {string.Join(", ", controlled)}: another window controls " +
                $"{(controlled.Count == 1 ? "it" : "them")}.");
        if (failed.Count > 0) problems.Add($"Could not end {string.Join(", ", failed)}.");
        if (problems.Count > 0) notify(string.Join(' ', problems), NoticeSeverity.Warning);
        else notify($"Ended {ended} {(ended == 1 ? "terminal" : "terminals")}.", NoticeSeverity.Success);
    }

    // Reads the host and the saved sessions afresh. Null when they cannot be read, which ends nothing.
    private async Task<(Guid Id, string Name)[]?> FindAsync()
    {
        await controller.RefreshListAsync();
        if (closing() || !controller.Connected) return null;
        var generation = controller.Generation;
        var saved = await SavedLayoutTerminals.TryReadAsync(generation, openSessions());
        if (saved is null && !closing())
            notify("Saved sessions could not be read, so no terminal was ended.", NoticeSeverity.Failure);
        if (saved is null || closing() || controller.Generation != generation) return null;
        return BackgroundTerminals.Find(controller.Sessions, windows(), saved)
            .Select(session => (session.Id, $"{titles.For(session.Id, session.Shell)} · {session.ProcessId}"))
            .ToArray();
    }
}
