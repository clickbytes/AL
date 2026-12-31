using System.Data.Common;
using AL.Workspaces;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace AL.Desktop;

/// <summary>What the windows and the host show now. Read on the window's thread.</summary>
internal sealed record LiveSessions(SessionHostInventory? Host, IReadOnlyDictionary<Guid, OpenSession> Open)
{
    /// <summary>The sessions that pane windows show.</summary>
    internal IReadOnlySet<Guid> PaneWindows { get; init; } = new HashSet<Guid>();
}

/// <summary>The Sessions page: the list on the left and the selected session on the right.</summary>
internal sealed class WorkspaceCatalogView : ToolPage
{
    private readonly SessionListView list;
    private readonly SessionDetailView detail;
    private readonly SessionLayoutsSection layouts;
    private readonly SessionRecoverySection recovery;
    private readonly EmptyState noSessions;
    private readonly Func<Task<LiveSessions>> readLive;
    private readonly SessionSummaryReader reader;
    private readonly WorkspaceCatalogPresenter presenter = new();
    private readonly Guid currentId;
    private LiveSessions live = new(null, new Dictionary<Guid, OpenSession>());

    internal WorkspaceCatalogView(Guid currentId, Func<Task<LiveSessions>> readLive, Func<Task> newSession,
        Func<Guid, Task<string>> open, Func<Guid, string, Task<string>> rename, Func<Guid, Task<string>> delete,
        SessionLayoutActions layoutActions, SessionRecoveryActions recoveryActions, IBrush text, IBrush muted, IBrush accent, IBrush border, IBrush background,
        SessionSummaryReader? sessionReader = null)
        : base("Sessions", "Saved groups of screens. Open one, or restore its layout.", text, muted)
    {
        this.currentId = currentId;
        this.readLive = readLive;
        reader = sessionReader ?? SessionSummaryReader.Stored();
        Background = background;
        list = new SessionListView(text, muted, border);
        layouts = new SessionLayoutsSection(layoutActions, text, muted, accent, border);
        recovery = new SessionRecoverySection(recoveryActions, text, muted, accent, border);
        detail = new SessionDetailView(text, muted, accent, border, recovery, layouts)
        {
            Margin = new Thickness(16, 0, 0, 0), Open = open
        };
        detail.Rename = async (id, name) =>
        {
            var message = await rename(id, name);
            await RefreshAsync(id);
            return message;
        };
        detail.Delete = async id =>
        {
            var message = await delete(id);
            await RefreshAsync();
            return message;
        };
        layouts.Changed += () => _ = UiCommand.RunAsync(() => RefreshAsync(), "Read sessions");
        list.SelectionChanged += () => _ = UiCommand.RunAsync(ShowSelectedAsync, "Read a session");

        Button NewSessionButton(string name)
        {
            var button = WorkspaceButtonStyle.CreateOutline("New session", accent, accent, name);
            WorkspaceButtonStyle.SetIcon(button, WorkspaceIcon.Plus);
            button.Click += (_, _) => _ = UiCommand.RunAsync(newSession, "New session");
            return button;
        }
        noSessions = new EmptyState(WorkspaceIcon.Sessions, "No saved sessions yet.",
            NewSessionButton("EmptyNewSession"), muted);
        SetBody(detail, NewSessionButton("NewFullSession"), list: list);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        presenter.Close();
        base.OnDetachedFromVisualTree(e);
    }

    internal bool TryCancelRename() => detail.TryCancelRename();

    internal async Task RefreshAsync(Guid? preferred = null)
    {
        var request = presenter.BeginList();
        var before = list.Selected?.Id;
        using var activity = Activity.Begin(before is null ? "Loading sessions…" : "Refreshing sessions…");
        try
        {
            var now = await readLive();
            var sessions = await Task.Run(() => reader.Read(now.Host, now.Open));
            if (!presenter.IsCurrent(request)) return;
            live = now;
            // A row that was chosen during the read stays chosen.
            var chosen = list.Selected?.Id;
            list.Show(sessions, chosen != before ? chosen : preferred ?? chosen ?? currentId);
            ShowEmpty(sessions.Count == 0 ? noSessions : null);
        }
        catch (Exception failure) when (IsReadFailure(failure))
        {
            if (!presenter.IsCurrent(request)) return;
            list.Show([], null);
            ShowEmpty(null);
            detail.Report($"Cannot list sessions. {failure.Message}");
            return;
        }
        // The list reports a selection only when it changed, and the details can be older than that.
        if (presenter.IsCurrent(request)) await ShowSelectedAsync();
    }

    /// <summary>Selects a session and brings its saved layouts into view.</summary>
    internal Task ShowLayoutsAsync(Guid id) => ShowSectionAsync(id, layouts);

    /// <summary>Selects a session and shows what gets its terminals back.</summary>
    internal Task ShowRecoveryAsync(Guid id)
    {
        recovery.Request(id);
        return ShowSectionAsync(id, recovery);
    }

    private async Task ShowSectionAsync(Guid id, Control section)
    {
        await RefreshAsync(id);
        Avalonia.Threading.Dispatcher.UIThread.Post(() => section.BringIntoView(),
            Avalonia.Threading.DispatcherPriority.Loaded);
    }

    private async Task ShowSelectedAsync()
    {
        var request = presenter.BeginPreview();
        if (list.Selected is not { } selected)
        {
            detail.Show(null);
            return;
        }
        var now = live;
        using var activity = Activity.Begin("Loading session details…");
        try
        {
            var read = await Task.Run(() => reader.ReadDetail(selected.Id, selected.Name, now.Host, now.Open));
            if (presenter.IsCurrent(request, selected.Id, list.Selected?.Id, this.IsAttachedToVisualTree()))
                detail.Show(read with { InPaneWindow = now.PaneWindows.Contains(read.Summary.Id) });
        }
        catch (Exception failure) when (IsReadFailure(failure))
        {
            if (presenter.IsCurrent(request, selected.Id, list.Selected?.Id, this.IsAttachedToVisualTree()))
            {
                // The details of the session before must not stay, or its actions would.
                detail.Show(null);
                detail.Report($"Cannot read this session. {failure.Message}");
            }
        }
    }

    private static bool IsReadFailure(Exception error) =>
        error is IOException or DbException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException;
}
