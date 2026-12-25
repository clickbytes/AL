using System.Data.Common;
using AL.Workspaces;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace AL.Desktop;

/// <summary>What the windows and the host show now. Read on the window's thread.</summary>
internal sealed record LiveSessions(SessionHostInventory? Host, IReadOnlyDictionary<Guid, OpenSession> Open);

/// <summary>The Sessions page: the list on the left and the selected session on the right.</summary>
internal sealed class WorkspaceCatalogView : Border
{
    private readonly SessionListView list;
    private readonly SessionDetailView detail;
    private readonly SessionLayoutsSection layouts;
    private readonly SessionRecoverySection recovery;
    private readonly Func<Task<LiveSessions>> readLive;
    private readonly SessionSummaryReader reader = SessionSummaryReader.Stored();
    private readonly WorkspaceCatalogPresenter presenter = new();
    private readonly Guid currentId;
    private LiveSessions live = new(null, new Dictionary<Guid, OpenSession>());

    internal WorkspaceCatalogView(Guid currentId, Func<Task<LiveSessions>> readLive, Func<Task> newSession,
        Func<Guid, Task<string>> open, Func<Guid, string, Task<string>> rename, Func<Guid, Task<string>> delete,
        SessionLayoutActions layoutActions, SessionRecoveryActions recoveryActions, IBrush text, IBrush muted, IBrush accent, IBrush border, IBrush background)
    {
        this.currentId = currentId;
        this.readLive = readLive;
        Background = background;
        list = new SessionListView(text, muted, border);
        layouts = new SessionLayoutsSection(layoutActions, text, muted, accent, border);
        recovery = new SessionRecoverySection(recoveryActions, text, muted, accent, border);
        detail = new SessionDetailView(text, muted, accent, border, recovery, layouts)
        {
            Margin = new Thickness(16, 8), MaxWidth = 860, Open = open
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
        list.NewSession += () => _ = UiCommand.RunAsync(newSession, "New session");

        var create = WorkspaceButtonStyle.CreateOutline("New session…", accent, accent, "NewFullSession");
        WorkspaceButtonStyle.SetIcon(create, WorkspaceIcon.Plus);
        create.Click += (_, _) => _ = UiCommand.RunAsync(newSession, "New session");
        var title = WorkspaceStyle.Label("Sessions", text);
        title.FontWeight = FontWeight.SemiBold;
        title.FontSize = 14;
        title.VerticalAlignment = VerticalAlignment.Center;
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 8), Children = { create, title } };
        DockPanel.SetDock(create, Dock.Right);
        DockPanel.SetDock(header, Dock.Top);

        var right = new ScrollEdgeShadows(new ScrollViewer { Content = detail });
        var columns = new Grid { ColumnDefinitions = new ColumnDefinitions("0.4*,*"), Children = { list, right } };
        columns.ColumnDefinitions[0].MinWidth = 160;
        columns.ColumnDefinitions[0].MaxWidth = 300;
        Grid.SetColumn(right, 1);
        var content = new Border { Child = columns, BorderBrush = border, BorderThickness = new Thickness(0, 1, 0, 0) };
        Child = new DockPanel { Margin = new Thickness(12), Children = { header, content } };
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
        var selected = preferred ?? list.Selected?.Id ?? currentId;
        try
        {
            var now = await readLive();
            var sessions = await Task.Run(() => reader.Read(now.Host, now.Open));
            if (!presenter.IsCurrent(request)) return;
            live = now;
            list.Show(sessions, selected);
        }
        catch (Exception failure) when (IsReadFailure(failure))
        {
            if (!presenter.IsCurrent(request)) return;
            list.Show([], null);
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
        try
        {
            var read = await Task.Run(() => reader.ReadDetail(selected.Id, selected.Name, now.Host, now.Open));
            if (presenter.IsCurrent(request, selected.Id, list.Selected?.Id, this.IsAttachedToVisualTree()))
                detail.Show(read);
        }
        catch (Exception failure) when (IsReadFailure(failure))
        {
            if (presenter.IsCurrent(request, selected.Id, list.Selected?.Id, this.IsAttachedToVisualTree()))
                detail.Report($"Cannot read this session. {failure.Message}");
        }
    }

    private static bool IsReadFailure(Exception error) =>
        error is IOException or DbException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException;
}
