using AL.Workspaces;
using Avalonia.Threading;

namespace AL.Desktop;

/// <summary>Samples folders on the UI thread, leaving the ordered writes to the storage queue.</summary>
internal sealed class TerminalFolderTracking(SessionController host, IPanes panes, IWindowLife life,
    WindowPhases phases, Func<bool> pageVisible, TerminalFolderWrites writes) : IDisposable
{
    private DispatcherTimer? timer;

    internal void Start(Action refresh)
    {
        if (timer is not null || life.Ending) return;
        timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        timer.Tick += (_, _) => Tick(refresh);
        timer.Start();
    }

    internal void Stop()
    {
        timer?.Stop();
        timer = null;
    }

    public void Dispose() => Stop();

    internal void Tick(Action refresh)
    {
        if (life.Ending || phases.IsRestoringLayout) return;
        if (!pageVisible()) refresh();
        if (!life.Ending && !phases.IsRestoringLayout && writes.Idle) _ = QueueAsync();
    }

    // Closing stops the timer first. A final snapshot can still request an ordered write.
    internal Task QueueAsync()
    {
        var candidates = new Dictionary<WorkspaceSessionLink, string>();
        void Collect(SessionController owner)
        {
            if (owner.ActiveWriter is null || owner.Current is not { Exited: false } live ||
                owner.Generation == Guid.Empty || TerminalFolders.Suggest(live.Shell, owner.Frame) is not { } path)
                return;
            candidates[new(owner.Generation, live.Id)] = path;
        }

        Collect(host);
        foreach (var pane in panes.Views.Values) Collect(pane.Controller);
        return writes.QueueAsync(candidates);
    }
}
