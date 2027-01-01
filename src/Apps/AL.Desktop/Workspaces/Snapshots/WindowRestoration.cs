using AL.Workspaces;
using Avalonia.Controls;

namespace AL.Desktop;

internal sealed record PendingSnapshotWindow(WindowRestoration Window, Func<Task> Attach);

internal sealed record RestoreSurface(Action<TerminalTheme?> Theme, Action<bool> Home, Action<WindowState> Mode,
    Action<WorkspaceDockSnapshot> Dock, Func<bool> Visible, Action Focus);

/// <summary>Stages one destination window. Until commit it may observe terminals, but never take control or save.</summary>
internal sealed class WindowRestoration(INewWindow destination, RestoredScreens registry, RestoredPanes panes,
    WindowNavigationState navigation, ScreenLayoutState screens, RestoreSurface surface, IRedraw redraw,
    BusyIndicator busy, INotices notices)
{
    internal INewWindow Destination => destination;
    internal bool StillOpen => surface.Visible() && !Closing;
    private bool Closing => destination.Phases.IsClosing;
    private IActivity Activity => busy;
    private INotices Notices => notices;

    // Held until the panes are bound. A window that is thrown away keeps it, so it never saves.
    private PhasePermit? restore;

    internal async Task OpenSingleAsync(WorkspaceWindowSnapshot saved, IReadOnlyList<WorkspacePaneRestore> plans,
        bool resume)
    {
        var prepared = await PrepareAsync(saved, plans, resume);
        try
        {
            await prepared.Attach();
            CompleteWorkspaceResume();
        }
        catch
        {
            await destination.DiscardAsync();
            throw;
        }
        await RestoreControlAsync([this], resume);
    }

    internal async Task<PendingSnapshotWindow> PrepareAsync(WorkspaceWindowSnapshot saved,
        IReadOnlyList<WorkspacePaneRestore> plans, bool resume, IOpenWindow? neighbour = null, bool ownPlace = false)
    {
        destination.Phases.TryEnter(WindowPhase.RestoringLayout, out restore, out _);
        try
        {
            if (resume) registry.Resume(saved.Id);
            return await ShowAsync(saved, plans, resume, neighbour, ownPlace);
        }
        catch
        {
            await destination.DiscardAsync();
            throw;
        }
    }

    internal async Task<PendingSnapshotWindow> ShowAsync(WorkspaceWindowSnapshot saved, IReadOnlyList<WorkspacePaneRestore> plans,
        bool resume, IOpenWindow? neighbour, bool ownPlace)
    {
        surface.Theme(saved.ThemeId is { } own ? TerminalTheme.All.Single(theme => theme.Name == own) : null);
        var pending = new List<PendingRestoredScreen>();
        var ids = new Dictionary<Guid, Guid>();
        surface.Home(saved.Tabs.Length == 0);
        foreach (var tab in saved.Tabs)
        {
            var screen = await panes.CreateAsync(tab, plans, preserveIds: resume);
            try { registry.Install(screen); }
            catch
            {
                await WindowRestoreAdapter.DisposeAsync(screen);
                throw;
            }
            pending.Add(screen);
            ids.Add(tab.Id, screen.ViewId);
            if (tab.Id == saved.ActiveTabId) navigation.SelectedScreen = screen.ViewId;
        }

        if (saved.Tabs.Length > 0) screens.SetLayout(ScreenLayoutState.Map(saved.VisibleScreens(), id => ids[id]));
        surface.Mode(saved.Mode switch
        {
            WorkspaceWindowMode.Maximized => WindowState.Maximized,
            WorkspaceWindowMode.FullScreen => WindowState.FullScreen,
            _ => WindowState.Normal
        });
        redraw.Layout();
        if (saved.Dock is { } dock) surface.Dock(dock);
        destination.ShowBeside(neighbour, ownPlace);
        using var joining = busy.Begin("Connecting to host…");
        await destination.Host.StartAsync();
        if (!destination.Host.Connected)
            throw new InvalidOperationException($"The session host did not accept the window. {destination.Host.Message}");
        return new PendingSnapshotWindow(this, async () =>
        {
            var count = 0;
            using var activity = busy.Begin("Restoring panes…", pending.Sum(screen => screen.Panes.Count));
            foreach (var screen in pending)
                await panes.AttachAsync(screen, allowPlaceholder: resume, resolved: () => activity.Report(++count));
        });
    }

    internal static async Task RestoreControlAsync(IReadOnlyList<WindowRestoration> windows, bool resume)
    {
        var checking = windows.Where(w => !w.Closing && w.Destination.Panes.Views.Count > 0)
            .Select(w => w.Activity.Begin("Checking control…")).ToArray();
        try
        {
            await RestoredControl.ClaimAsync(windows.Where(w => !w.Closing).SelectMany(w =>
                w.Destination.Panes.Views.Values.Select(pane => (pane.Controller, pane == w.Destination.Panes.ActivePane))));
        }
        finally
        {
            foreach (var activity in checking) activity.Dispose();
        }
        foreach (var window in windows.Where(w => !w.Closing))
        {
            var outcome = RestoreOutcome.Inspect(window.Destination.Panes.Views.Values.Select(pane => pane.Controller));
            window.Notices.Post(outcome.Describe(resume), outcome.Severity);
        }
    }

    internal void CompleteWorkspaceResume()
    {
        restore?.Dispose();
        // The screens now follow the terminals that ended during the restore.
        redraw.Window();
        redraw.Sessions();
        if (!Closing) surface.Focus();
    }
}
