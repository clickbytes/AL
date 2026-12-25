using System.Data.Common;

namespace AL.Desktop;

// The count of terminals in background, and ending all of them.
internal sealed partial class TerminalWindow
{
    private IReadOnlySet<Guid> savedTerminals = new HashSet<Guid>();
    // What the saved terminals were read for. A change of it reads them again.
    private string? savedTerminalsFor;

    /// <summary>Whether closing this window leaves the app without one. Checks replace it.</summary>
    internal Func<bool>? ClosesAsLastWindow { get; set; }

    // False keeps the window open. Windows gives no time to ask when it shuts down.
    private async Task<bool> ConfirmRunningTerminalsAsync()
    {
        var running = controller.Sessions.Count(session => !session.Exited);
        if (systemShutdown || running == 0 || !(ClosesAsLastWindow?.Invoke() ?? RunningTerminalsNotice.IsLastWindow(this)) ||
            RunningTerminalsNotice.Silenced) return true;
        return await RunningTerminalsNotice.ShowAsync(this, DialogTheme, running,
            (text, severity) => Notify(text, severity));
    }

    private Func<Guid, bool>[] WindowsWithPanes() =>
        OpenTerminalWindows().Where(window => !ReferenceEquals(window, this)).Append(this)
            .Select(window => (Func<Guid, bool>)window.Shows).ToArray();

    private HashSet<Guid> OpenSessions() =>
        OpenTerminalWindows().OfType<IWorkspaceWindow>().Where(window => !window.IsClosing)
            .Select(window => window.Workspace.Id).Append(Workspace.Id).ToHashSet();

    private int TerminalsInBackground()
    {
        ReadSavedTerminals();
        return BackgroundTerminals.Count(controller.Sessions, WindowsWithPanes(), savedTerminals);
    }

    private void BackgroundTerminalsChanged()
    {
        savedTerminalsFor = null;
        RefreshStatusBar();
    }

    private void ReadSavedTerminals()
    {
        if (closing || !controller.Connected) return;
        var generation = controller.Generation;
        var open = OpenSessions();
        var key = string.Join(' ', open.Order().Prepend(generation)
            .Concat(controller.Sessions.Select(session => session.Id)));
        if (key == savedTerminalsFor) return;
        savedTerminalsFor = key;
        _ = UiCommand.RunAsync(async () =>
        {
            IReadOnlySet<Guid> read;
            try { read = await Task.Run(() => SavedLayoutTerminals.Read(generation, open)); }
            catch (Exception failure) when (IsSavedSessionFailure(failure))
            {
                // The count keeps what it knew. Ending them reads again and refuses when it cannot.
                UiFailureReporter.Record(failure, "Saved sessions for the background count");
                return;
            }
            if (closing || savedTerminalsFor != key) return;
            savedTerminals = read;
            RefreshStatusBar();
        }, "Count terminals in background");
    }

    private static bool IsSavedSessionFailure(Exception failure) =>
        failure is DbException or IOException or InvalidDataException or UnauthorizedAccessException or
            InvalidOperationException;

    /// <summary>Asks once and ends every terminal in background that no other window controls.</summary>
    private async Task EndBackgroundTerminalsAsync()
    {
        if (!CanStartClose) return;
        if (!controller.Connected)
        {
            Notify("Connect to the session host first. Nothing was ended.", NoticeSeverity.Warning);
            return;
        }
        closingPanes = true;
        try
        {
            if (await FindBackgroundAsync() is not { } found) return;
            if (found.Length == 0)
            {
                Notify("No terminals are in background.", NoticeSeverity.Information);
                return;
            }
            var names = string.Join(", ", found.Select(item => item.Name));
            var one = found.Length == 1;
            if (!await ConfirmAsync($"End {found.Length} {(one ? "terminal" : "terminals")} in background?",
                    $"{names} and {(one ? "its" : "their")} child processes will be terminated.", "End terminals",
                    ConfirmationKind.Destructive, WorkspaceIcon.Stop) || closing)
            {
                if (!closing) Notify("Nothing was ended.", NoticeSeverity.Information);
                return;
            }
            // A terminal that got a pane while the question was open is no longer in background.
            if (await FindBackgroundAsync() is not { } current) return;
            var asked = found.Select(item => item.Id).ToHashSet();
            var controlled = new List<string>();
            var failed = new List<string>();
            var ended = 0;
            foreach (var (id, name) in current.Where(item => asked.Contains(item.Id)))
            {
                if (closing) return;
                switch (await TerminalEnder.EndAsync(controller, id, onlyIfIdle: false))
                {
                    case EndResult.Ended: ended++; break;
                    case EndResult.Controlled: controlled.Add(name); break;
                    case EndResult.Gone: break;
                    default: failed.Add(name); break;
                }
            }
            if (closing) return;
            if (controlled.Count > 0)
                Notify($"Skipped {string.Join(", ", controlled)}: another window controls " +
                    $"{(controlled.Count == 1 ? "it" : "them")}.", NoticeSeverity.Warning);
            else if (failed.Count > 0)
                Notify($"Could not end {string.Join(", ", failed)}.", NoticeSeverity.Warning);
            else Notify($"Ended {ended} {(ended == 1 ? "terminal" : "terminals")}.", NoticeSeverity.Success);
        }
        finally
        {
            closingPanes = false;
            if (!closing) BackgroundTerminalsChanged();
        }
    }

    // Reads the host and the saved sessions afresh. Null when they cannot be read, which ends nothing.
    private async Task<(Guid Id, string Name)[]?> FindBackgroundAsync()
    {
        await controller.RefreshListAsync();
        if (closing || !controller.Connected) return null;
        var generation = controller.Generation;
        var open = OpenSessions();
        IReadOnlySet<Guid> saved;
        try { saved = await Task.Run(() => SavedLayoutTerminals.Read(generation, open)); }
        catch (Exception failure) when (IsSavedSessionFailure(failure))
        {
            if (!closing) Notify("Saved sessions could not be read, so no terminal was ended.", NoticeSeverity.Failure);
            return null;
        }
        if (closing || controller.Generation != generation) return null;
        return BackgroundTerminals.Find(controller.Sessions, WindowsWithPanes(), saved)
            .Select(session => (session.Id, $"{AgentPaneTitle.For(session.Id, session.Shell)} · {session.ProcessId}"))
            .ToArray();
    }
}
