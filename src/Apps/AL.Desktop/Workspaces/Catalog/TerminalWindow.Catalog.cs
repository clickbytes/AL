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
        catalogView.DeleteSavedSession = DeleteSavedSessionAsync;
        catalogView.Renamed += RenameOpenSession;
        return catalogView;
    }

    private Task OpenSessionCatalogAsync()
    {
        if (!closing) tools.Open("Sessions");
        return Task.CompletedTask;
    }

    private Task NewSessionAsync() => NewSessionAsync(null);

    private async Task NewSessionAsync(Guid? project)
    {
        if (closing || openingWorkspace || !AllowsAction(AL.Commands.CapabilityRegistry.NewSession)) return;
        openingWorkspace = true;
        try
        {
            var accepted = await WorkspaceSnapshotDialog.NameWithMarkerAsync(this, "New session", "Session name", "Create", null, null);
            if (closing || accepted is null) return;
            var (name, markerId) = accepted.Value;
            var context = WorkspaceContext.Create();
            context.DisplayName = name;
            context.SessionMarkerId = markerId;
            await Task.Run(() =>
            {
                if (project is Guid projectId) WorkspaceStorage.Projects().Assign(context.Id, projectId, name);
                else WorkspaceStorage.Catalog().Create(context.Id, name);
            });
            if (project.HasValue) await RefreshProjectsAsync();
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

    internal Task<string> OpenCatalogEntryAsync(Guid id, bool history) =>
        OpenCatalogEntryAsync(id, history, static () => false);

    private async Task<string> OpenCatalogEntryAsync(Guid id, bool history, Func<bool> canceled)
    {
        if (closing || openingWorkspace) return "Another session operation is in progress.";
        openingWorkspace = true;
        try
        {
            var coordinator = new WorkspaceOpenCoordinator(ReadWorkspaceAsync, FocusExisting, OpenHistory,
                snapshot => GetResumePlansAsync(snapshot), ResumeWorkspaceAsync);
            return await coordinator.OpenAsync(id, history, () => closing || canceled());
        }
        catch (Exception failure) when (IsMainSnapshotFailure(failure) ||
            failure is TimeoutException or OperationCanceledException)
        {
            return $"Could not open session. {failure.Message}";
        }
        finally { openingWorkspace = false; }
    }

    private static Task<(WorkspaceSnapshot? Snapshot, string? DisplayName)> ReadWorkspaceAsync(Guid id, bool history) =>
        Task.Run(() =>
        {
            var snapshot = history ? null : WorkspaceStorage.Open().LatestCompatible(id);
            var entry = WorkspaceStorage.Catalog().Find(id);
            return (snapshot, entry is null ? null : WorkspaceCatalogView.DisplayName(entry));
        });

    private static void OpenHistory(WorkspaceContext context)
    {
        var window = new TerminalWindow(false, context);
        window.Show();
        window.FocusWorkspace(history: true);
    }

    private static bool FocusExisting(Guid id, bool history)
    {
        if (FindOpenWorkspace(id, history) is not { } window) return false;
        window.FocusWorkspace(history);
        return true;
    }

    private void FocusWorkspace(bool history)
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        if (history) tools.Open("Layouts");
        else tools.ReturnToTerminal();
        Activate();
        if (!history) ActiveTerminal.Focus();
    }

    private static async Task<bool> ResumeWorkspaceAsync(WorkspaceContext context, WorkspaceSnapshot snapshot,
        WorkspaceAttachPlan plans, Func<bool> canceled)
    {
        var opened = await WorkspaceRestoreCoordinator.OpenAsync(context,
            new WorkspaceRestoreSelection(snapshot, null), plans.Panes, canceled, resume: true);
        // Prefer active copies across windows. The host still decides whether the writer is free.
        var candidates = opened.SelectMany(window => window.panes.Values.Select(pane =>
            (Window: window, Pane: pane, Active: pane == window.ActivePane))).OrderByDescending(item => item.Active).ToArray();
        var claimed = new HashSet<(Guid Host, Guid Session)>();
        foreach (var (window, pane, _) in candidates)
        {
            if (window.closing || !window.panes.Values.Contains(pane) ||
                pane.Controller.Current is not { Exited: false } session) continue;
            if (claimed.Add((pane.Controller.Generation, session.Id)))
                await pane.Controller.ClaimIfFreeAsync();
        }
        if (opened.FirstOrDefault(w => !w.closing) is not { } target) return false;
        foreach (var window in opened.Where(w => !w.closing)) window.controller.SetMessage("Workspace restored.");
        if (!canceled()) target.FocusWorkspace(history: false);
        return true;
    }
}
