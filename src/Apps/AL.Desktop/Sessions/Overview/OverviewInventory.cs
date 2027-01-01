using AL.Session.Contracts;
using Avalonia;
using Avalonia.Controls;

namespace AL.Desktop;

/// <summary>Refreshes the terminal rows and limit groups while Explorer is open.</summary>
internal sealed class OverviewInventory(SessionController controller, IOpenWindows windows, IWindowLife life,
    SessionOverviewPresenter presenter, ExplorerTree tree, Border sidebar, IRedraw redraw) : IDisposable
{
    private SessionOverviewView? attached;
    private Func<Task>? refreshProjects;
    private readonly OverviewCapacityPresenter overviewCapacity = new();
    // Read from storage, so they arrive after the list of the host.
    private IReadOnlyDictionary<Guid, TerminalPlace> savedPlaces = new Dictionary<Guid, TerminalPlace>();
    private IReadOnlyDictionary<Guid, string> terminalFolders = new Dictionary<Guid, string>();
    private readonly HashSet<Guid> factsRead = [];
    private bool readingFacts;

    internal void Attach(SessionOverviewView view, Func<Task> loadProjects)
    {
        attached = view;
        refreshProjects = loadProjects;
        sidebar.PropertyChanged += VisibilityChanged;
    }

    private void VisibilityChanged(object? sender, AvaloniaPropertyChangedEventArgs change)
    {
        if (change.Property != Visual.IsVisibleProperty) return;
        overviewCapacity.Clear();
        if (!sidebar.IsVisible || attached is not { } view) return;
        factsRead.Clear();
        redraw.Overview();
        _ = refreshProjects!();
        RefreshOverviewDomains(view);
    }

    public void Dispose()
    {
        sidebar.PropertyChanged -= VisibilityChanged;
        overviewCapacity.Clear();
        attached = null;
        refreshProjects = null;
    }

    internal void Refresh(IReadOnlyList<SessionInfo> sessions, SessionController? activePanel,
        Func<Guid, SessionController?>? findPanel = null)
    {
        if (attached is not { } view) return;
        var generation = controller.Generation;
        if (sidebar.IsVisible && generation != overviewCapacity.Generation && generation != Guid.Empty)
            RefreshOverviewDomains(view);
        if (sidebar.IsVisible && !readingFacts && generation != Guid.Empty &&
            sessions.Any(session => !factsRead.Contains(session.Id)))
            _ = UiCommand.RunAsync(() => ReadTerminalFactsAsync(generation, sessions.Select(session => session.Id).ToArray()),
                "Read terminal places");
        var openPlaces = tree.Places();
        var rows = presenter.Rows(sessions, generation, controller.Connected, activePanel?.ActiveWriter?.Id, id =>
        {
            var panel = activePanel?.Current?.Id == id ? activePanel : findPanel?.Invoke(id);
            return panel?.Generation == generation && panel.Current?.Id == id ? panel.Current : null;
        }, id => new(openPlaces.GetValueOrDefault(id) ?? savedPlaces.GetValueOrDefault(id),
            terminalFolders.GetValueOrDefault(id)));
        view.Update(rows, controller.Connected, controller.Connected && !controller.Busy);
        if (!controller.Connected)
        {
            overviewCapacity.Clear();
            view.UpdateDomains("Limit group capacities unknown.");
        }
    }

    private async Task ReadTerminalFactsAsync(Guid generation, Guid[] sessions)
    {
        readingFacts = true;
        try
        {
            // A session with a window says itself where its panes are.
            var open = windows.All.Where(window => window.Screens.Views.Count > 0)
                .Select(window => window.Workspace.Id).ToHashSet();
            var (places, folders) = await Task.Run(() =>
            {
                var store = WorkspaceStorage.Folders();
                var found = new Dictionary<Guid, string>();
                foreach (var id in sessions)
                    if (TerminalFolders.Resolve(store, new(generation, id), "") is { Length: > 0 } folder)
                        found[id] = folder;
                return (SessionSummaryReader.Stored().Places(generation, open), found);
            });
            savedPlaces = places;
            terminalFolders = folders;
        }
        // The rows stay without their folders and saved places when storage cannot be read.
        catch (Exception e) when (TerminalArchiveMaintenance.Expected(e) ||
            e is System.Data.Common.DbException or NotSupportedException or System.Runtime.InteropServices.COMException) { }
        finally
        {
            factsRead.UnionWith(sessions);
            readingFacts = false;
        }
        if (!life.Ending) redraw.Window();
    }

    private void RefreshOverviewDomains(SessionOverviewView view)
    {
        if (life.Ending || !controller.Connected || controller.Generation == Guid.Empty) return;
        var generation = controller.Generation;
        _ = overviewCapacity.RefreshAsync(generation, controller.ReadDomainsAsync, message =>
        {
            if (!life.Ending && controller.Generation == generation && sidebar.IsVisible) view.UpdateDomains(message);
        });
    }
}
