using AL.Workspaces;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private WorkspaceCatalogView catalogView = null!;
    private bool openingWorkspace;

    private WorkspaceCatalogView BuildSessionCatalog()
    {
        catalogView = new WorkspaceCatalogView(Workspace.Id, OpenCatalogEntryAsync, NewSessionAsync,
            Text, Muted, Accent, ThemeBorder, ThemeBackground);
        catalogView.CurrentTitle = () => Workspace.DisplayName;
        catalogView.Renamed += RenameOpenSession;
        return catalogView;
    }

    private Task OpenSessionCatalogAsync()
    {
        if (!closing) tools.Open("Sessions");
        return Task.CompletedTask;
    }

    private async Task NewSessionAsync()
    {
        if (closing || openingWorkspace || !AllowsAction(AL.Commands.CapabilityRegistry.NewSession)) return;
        openingWorkspace = true;
        try
        {
            var name = await WorkspaceSnapshotDialog.NameAsync(this, "New session", "Session name", "Create");
            if (closing || name is null) return;
            var context = WorkspaceContext.Create();
            context.DisplayName = name;
            await Task.Run(() => WorkspaceStorage.Catalog().Create(context.Id, name));
            if (closing) return;
            var window = new TerminalWindow(diagnostic: false, workspace: context, createDefault: true);
            window.Show();
            if (tools.Current == "Sessions") await catalogView.RefreshAsync(context.Id);
        }
        catch (Exception failure) when (IsMainSnapshotFailure(failure))
        {
            if (!closing) controller.SetMessage($"Could not create session. {failure.Message}");
        }
        finally { openingWorkspace = false; }
    }

    private static TerminalWindow? FindOpenWorkspace(Guid id, bool history) =>
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Windows.OfType<TerminalWindow>()
            .Where(candidate => candidate.Workspace.Id == id && !candidate.closing && !candidate.restoringMainSnapshot &&
                (history || candidate.tabs.Views.Count > 0))
            .OrderByDescending(candidate => candidate.tabs.Views.Count > 0).FirstOrDefault();

    internal async Task<string> OpenCatalogEntryAsync(Guid id, bool history)
    {
        if (closing || openingWorkspace) return "Another session operation is in progress.";
        openingWorkspace = true;
        try
        {
            if (FindOpenWorkspace(id, history) is { } existing) return Focus(existing);
            var context = new WorkspaceContext(id);
            var (snapshot, entry) = await Task.Run(() => (WorkspaceStorage.Open().LatestCompatible(id),
                WorkspaceStorage.Catalog().Find(id)));
            if (entry is not null) context.DisplayName = WorkspaceCatalogView.DisplayName(entry);
            if (closing) return "The source window is closing.";
            if (FindOpenWorkspace(id, history) is { } active) return Focus(active);
            if (history)
            {
                var window = new TerminalWindow(false, context);
                window.Show();
                return Focus(window);
            }
            if (snapshot is null) return "No compatible layout is available. Open Saved layouts to inspect the history.";
            var plans = await GetResumePlansAsync(snapshot);
            if (closing) return "The source window is closing.";
            if (FindOpenWorkspace(id, history) is { } resumed) return Focus(resumed);
            var opened = await WorkspaceRestoreCoordinator.OpenAsync(context,
                new WorkspaceRestoreSelection(snapshot, null), plans.Panes, () => closing, resume: true);
            return Focus(opened[0]);
        }
        catch (Exception failure) when (IsMainSnapshotFailure(failure))
        {
            return $"Could not open session. {failure.Message}";
        }
        finally { openingWorkspace = false; }

        string Focus(TerminalWindow window)
        {
            if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
            if (history) window.tools.Open("Layouts");
            else window.tools.ReturnToTerminal();
            window.Activate();
            if (!history) window.ActiveTerminal.Focus();
            return history ? "Opened saved layouts." : "Session opened.";
        }
    }
}
