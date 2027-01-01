using Avalonia.Controls;

namespace AL.Desktop;

internal enum CloseScope { Pane, Screen }

/// <summary>A live terminal that loses a pane.</summary>
/// <param name="Holder">The controller that shows it, or any controller of the window.</param>
/// <param name="CanWrite">The window holds its writer lease.</param>
internal sealed record ClosingTerminal(Guid Id, string Name, SessionController Holder, bool CanWrite);

/// <summary>
/// Applies <see cref="CloseRule"/> to the terminals of one user action: it asks at most once, ends what may end and
/// tells which panes stay. It changes no layout.
/// </summary>
internal static class TerminalCloser
{
    /// <returns>
    /// The terminals whose panes stay, or null when nothing may change: the person cancelled or the window moved on.
    /// The reason is already said.
    /// </returns>
    /// <param name="readElsewhere">
    /// The terminals that a pane which stays open shows, or that a saved session holds. Null when that cannot be read,
    /// which ends nothing. Asked again after the person answered.
    /// </param>
    /// <param name="stillCurrent">Whether the panes are still the ones that the person chose to close.</param>
    /// <param name="ending">Called once, before the first terminal is ended.</param>
    internal static async Task<IReadOnlySet<Guid>?> RunAsync(Window owner, TerminalTheme theme, CloseScope scope,
        IReadOnlyList<ClosingTerminal> terminals, Func<Task<IReadOnlySet<Guid>?>> readElsewhere,
        Func<bool> stillCurrent, Action ending, Action<string, NoticeSeverity> notify)
    {
        var before = await readElsewhere();
        var plan = await Task.WhenAll(terminals.Select(async terminal =>
        {
            var shared = before?.Contains(terminal.Id) != false;
            var idle = terminal.CanWrite && !shared ? await terminal.Holder.ReadIdleAsync(terminal.Id) : null;
            return (Terminal: terminal, Decision: CloseRule.Decide(!terminal.CanWrite, shared, idle));
        }));
        if (!stillCurrent()) return Stop(CloseNotices.Changed);
        var answer = CloseAnswer.Cancel;
        var busy = plan.Where(item => item.Decision == CloseDecision.Ask).Select(item => item.Terminal).ToArray();
        if (busy.Length > 0)
        {
            answer = await AskAsync(owner, theme, scope, busy);
            if (answer == CloseAnswer.Cancel) return Stop(CloseNotices.Cancelled);
            if (!stillCurrent()) return Stop(CloseNotices.Changed);
        }
        // Another window can have opened one of them while the host answered or the question was open.
        var after = await readElsewhere();
        if (!stillCurrent()) return Stop(CloseNotices.Changed);

        ending();
        var kept = new HashSet<Guid>();
        int ended = 0, gone = 0, background = 0;
        foreach (var (terminal, decision) in plan)
        {
            var shared = after?.Contains(terminal.Id) != false;
            if (before is null || after is null)
                notify($"Saved sessions could not be read, so {terminal.Name} keeps running.", NoticeSeverity.Warning);
            else if (decision == CloseDecision.Remove)
            {
                if (!terminal.CanWrite && !shared)
                    notify($"{terminal.Name} is read-only here, so it keeps running.", NoticeSeverity.Information);
            }
            else if (shared)
                notify($"{terminal.Name} is now open elsewhere, so only this pane was closed.",
                    NoticeSeverity.Information);
            else if (decision == CloseDecision.Ask && answer == CloseAnswer.Background)
            {
                background++;
                notify($"{terminal.Name} keeps running in background.", NoticeSeverity.Success);
            }
            else
            {
                var result = await TerminalEnder.EndAsync(terminal.Holder, terminal.Id,
                    onlyIfIdle: decision == CloseDecision.End);
                if (result == EndResult.Ended) ended++;
                if (result == EndResult.Gone) gone++;
                var refusal = result switch
                {
                    EndResult.Busy =>
                        $"{terminal.Name} may be running something now, so it was not ended and its pane stays.",
                    EndResult.Controlled =>
                        $"Another window controls {terminal.Name}, so it was not ended and its pane stays.",
                    EndResult.Failed => $"{terminal.Name} could not be ended, so its pane stays.",
                    _ => null
                };
                if (refusal is null) continue;
                kept.Add(terminal.Id);
                notify(refusal, NoticeSeverity.Warning);
            }
        }
        if (plan.Length > 1)
        {
            var summary = new List<string>();
            if (ended > 0) summary.Add($"{ended} ended");
            if (gone > 0) summary.Add($"{gone} already gone");
            if (background > 0) summary.Add($"{background} moved to background");
            var untouched = plan.Length - ended - gone - background - kept.Count;
            if (untouched > 0) summary.Add($"{untouched} left alone");
            if (kept.Count > 0) summary.Add($"{kept.Count} could not close");
            notify(string.Join(" · ", summary), kept.Count > 0 || before is null || after is null
                ? NoticeSeverity.Warning : NoticeSeverity.Information);
        }
        return kept;

        IReadOnlySet<Guid>? Stop(string why)
        {
            notify(why, NoticeSeverity.Information);
            return null;
        }
    }

    private static Task<CloseAnswer> AskAsync(Window owner, TerminalTheme theme, CloseScope scope,
        IReadOnlyList<ClosingTerminal> busy)
    {
        var names = string.Join(", ", busy.Select(terminal => terminal.Name));
        return scope == CloseScope.Pane
            ? CloseTerminalDialog.ShowAsync(owner, theme, "Close pane?", $"{names} may still be running something.",
                "End terminal")
            : CloseTerminalDialog.ShowAsync(owner, theme, "Close screen?",
                busy.Count == 1
                    ? $"1 terminal on this screen may still be running something: {names}."
                    : $"{busy.Count} terminals on this screen may still be running something: {names}.",
                busy.Count == 1 ? "End terminal" : "End terminals");
    }
}
