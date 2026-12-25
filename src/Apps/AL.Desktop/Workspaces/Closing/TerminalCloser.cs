using Avalonia.Controls;

namespace AL.Desktop;

internal enum CloseScope { Pane, Screen }

/// <summary>A live terminal that loses a pane.</summary>
/// <param name="Holder">The controller that shows it, or any controller of the window.</param>
/// <param name="CanWrite">The window holds its writer lease.</param>
internal sealed record ClosingTerminal(Guid Id, string Name, SessionController Holder, bool CanWrite, bool ShownElsewhere);

/// <summary>
/// Applies <see cref="CloseRule"/> to the terminals of one user action: it asks at most once, ends what may end and
/// tells which panes stay. It changes no layout.
/// </summary>
internal static class TerminalCloser
{
    /// <returns>
    /// The terminals whose panes stay, or null when nothing may change: the person cancelled or the window moved on.
    /// </returns>
    /// <param name="stillCurrent">Whether the panes are still the ones that the person chose to close.</param>
    internal static async Task<IReadOnlySet<Guid>?> RunAsync(Window owner, TerminalTheme theme, CloseScope scope,
        IReadOnlyList<ClosingTerminal> terminals, Func<bool> stillCurrent, Action<string, NoticeSeverity> notify)
    {
        var plan = await Task.WhenAll(terminals.Select(async terminal =>
        {
            var idle = terminal.CanWrite && !terminal.ShownElsewhere
                ? await terminal.Holder.ReadIdleAsync(terminal.Id) : null;
            return (Terminal: terminal, Decision: CloseRule.Decide(!terminal.CanWrite, terminal.ShownElsewhere, idle));
        }));
        if (!stillCurrent()) return null;
        var answer = CloseAnswer.Cancel;
        var busy = plan.Where(item => item.Decision == CloseDecision.Ask).Select(item => item.Terminal).ToArray();
        if (busy.Length > 0)
        {
            answer = await AskAsync(owner, theme, scope, busy);
            if (answer == CloseAnswer.Cancel || !stillCurrent())
            {
                notify("Nothing was closed.", NoticeSeverity.Information);
                return null;
            }
        }

        var kept = new HashSet<Guid>();
        foreach (var (terminal, decision) in plan)
        {
            if (decision == CloseDecision.Remove)
            {
                if (!terminal.ShownElsewhere)
                    notify($"{terminal.Name} is read-only here, so it keeps running.", NoticeSeverity.Information);
            }
            else if (decision == CloseDecision.Ask && answer == CloseAnswer.Background)
                notify($"{terminal.Name} keeps running in background.", NoticeSeverity.Success);
            else
            {
                switch (await TerminalEnder.EndAsync(terminal.Holder, terminal.Id, onlyIfIdle: decision == CloseDecision.End))
                {
                    case EndResult.Busy:
                        kept.Add(terminal.Id);
                        notify($"{terminal.Name} may be running something now, so it was not ended and its pane stays.",
                            NoticeSeverity.Warning);
                        break;
                    case EndResult.Controlled:
                        kept.Add(terminal.Id);
                        notify($"Another window controls {terminal.Name}, so it was not ended and its pane stays.",
                            NoticeSeverity.Warning);
                        break;
                    case EndResult.Failed:
                        kept.Add(terminal.Id);
                        notify($"{terminal.Name} could not be ended, so its pane stays.", NoticeSeverity.Warning);
                        break;
                }
            }
        }
        return kept;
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
