using AL.Workspaces;
using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private WorkspaceCatalogView catalogView = null!;
    private readonly SessionOperation sessionOperation = new();
    private bool openingWorkspace
    {
        get => sessionOperation.Opening;
        set => sessionOperation.Opening = value;
    }

    private CatalogWindows CatalogWindows => field ??= new(Context.Windows, () =>
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Windows
            .OfType<TerminalWindow>().Select(window => window.Seen) ?? []);

    private CatalogEntries CatalogEntries => field ??= new(CatalogWindows, Context.Life, Dialogs, tools,
        ReadHomeInventoryAsync, id => OpenTerminalWindows().OfType<IWorkspaceWindow>().Any(w => w.Workspace.Id == id),
        RenameOpenSession, IsMainSnapshotFailure);

    private CatalogOpening CatalogOpening => field ??= new(CatalogWindows, sessionOperation, Context.Life, Context.Activity,
        tools, new RestoreWindows(this), () => firstScreenPending, () => ShownInFrame.CloseReplacedInFrame(),
        IsMainSnapshotFailure);

    private CatalogCreation CatalogCreation => field ??= new(CatalogWindows, sessionOperation, Context.NewWindows,
        Context.Life, Dialogs, Context.Activity, Notices, tools, Projects.Updates, id => catalogView.RefreshAsync(id),
        () => ShownInFrame.CloseReplacedInFrame(), IsMainSnapshotFailure);

    private WorkspaceCatalogView BuildSessionCatalog()
    {
        parts.Sessions.BindRecovery(CreateRecovery);
        parts.Sessions.Snapshots = new(() => CaptureMainWindow(), SaveMainSnapshotAsync, RestoreMainLayoutAsync,
            () => ActiveTerminal.Focus());
        return catalogView = new WorkspaceCatalogView(Workspace.Id,
            ReadLiveSessionsAsync, NewSessionAsync, OpenCatalogEntryAsync, RenameSavedSessionAsync,
            DeleteSavedSessionAsync,
            new SessionLayoutActions(CatalogEntries.SaveSessionLayoutAsync, CatalogOpening.RestoreSessionLayoutAsync,
                PlanMainRestore, CatalogEntries.DeleteSavedLayoutAsync),
            new SessionRecoveryActions(RecoveryBlocker, StartSessionTerminalsAsync,
                RecoveryCommands.RunRecoveryExtraAsync),
            Text, Muted, Accent, ThemeBorder, ThemeBackground, Services.Titles);
    }

    private async Task OpenSessionCatalogAsync()
    {
        if (!closing) await tools.OpenAsync("Sessions");
    }

    private async Task OpenSessionLayoutsAsync()
    {
        if (!closing && await tools.OpenAsync("Sessions")) await catalogView.ShowLayoutsAsync(Workspace.Id);
    }

    private Task<string> RenameSavedSessionAsync(Guid id, string name) => CatalogEntries.RenameSavedSessionAsync(id, name);
    private Task<string> DeleteSavedSessionAsync(Guid id) => CatalogEntries.DeleteSavedSessionAsync(id);
    private Task<LiveSessions> ReadLiveSessionsAsync() => CatalogEntries.ReadLiveSessionsAsync();
    private Task NewSessionAsync() => NewSessionAsync(null);
    private Task NewSessionAsync(Guid? project) => CreateSessionAsync(project, null);
    private Task CreateSessionAsync(Guid? project, string? firstFolder, Func<bool>? stillCurrent = null) =>
        CatalogCreation.CreateSessionAsync(project, firstFolder, stillCurrent);
    internal Task<string> OpenCatalogEntryAsync(Guid id) => CatalogOpening.OpenCatalogEntryAsync(id);
    private Task<string> OpenCatalogEntryAsync(Guid id, Func<bool> canceled) =>
        CatalogOpening.OpenCatalogEntryAsync(id, canceled);
    private TerminalWindow? FindOpenWorkspace(Guid id) => (CatalogWindows.Find(id) as Self)?.Window;
    private void FocusWorkspace() => CatalogWindows.Focus(Seen);

    private sealed class RestoreWindows(TerminalWindow neighbour) : IRestoreWindows
    {
        public async Task<IReadOnlyList<IOpenWindow>> OpenAsync(WorkspaceContext context,
            WorkspaceRestoreSelection selection, IReadOnlyList<WorkspacePaneRestore> plans, Func<bool> canceled,
            bool resume = false, bool ownPlace = false) =>
            (await WorkspaceRestoreCoordinator.OpenAsync(context, selection, plans, canceled, resume, neighbour, ownPlace))
                .Select(window => window.Seen).ToArray();
    }
}
