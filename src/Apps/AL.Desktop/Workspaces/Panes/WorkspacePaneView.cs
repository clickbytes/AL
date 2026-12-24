using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed class WorkspacePaneView : Border, IAsyncDisposable
{
    private readonly WorkspacePane pane;
    private readonly Button take = new() { Content = "Take control" };
    private readonly PaneHeader header;
    private readonly TerminalResizeController resize;
    private TerminalFrame? displayedFrame;
    private Task? connecting;
    private Task? disposal;
    private bool disposed;
    private bool selected;
    private long activation;
    private TerminalTheme theme;
    private string? placeholder;
    private bool restoreOwnerChanged;
    private Button? reconnect;
    private readonly Grid terminalLayer = new();

    internal void ShowReconnectAction(string? destination, Func<Task> connect)
    {
        var action = WorkspaceButtonStyle.CreateThemed("Reconnect SSH", WorkspaceButtonVariant.Primary, theme);
        reconnect = action;
        action.Name = "ReconnectSshPane";
        action.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
        ToolTip.SetTip(action, destination);
        action.Click += async (_, _) =>
        {
            if (disposed || !action.IsEnabled) return;
            action.IsEnabled = false;
            try { await connect(); }
            finally { if (!disposed) action.IsEnabled = true; }
        };
        var body = (DockPanel)Child!;
        DockPanel.SetDock(action, Dock.Top);
        body.Children.Insert(body.Children.IndexOf(terminalLayer), action);
    }

    internal WorkspacePaneView(WorkspacePane pane, Action<Guid> activated, TerminalTheme theme)
    {
        this.pane = pane;
        this.theme = theme;
        ClipToBounds = true;
        BorderThickness = new Thickness(1);
        header = new PaneHeader(take);
        DockPanel.SetDock(header, Dock.Top);
        terminalLayer.Children.Add(Terminal);
        Child = new DockPanel { Children = { header, Footer, terminalLayer } };

        AutomationProperties.SetName(Terminal, "Terminal pane");
        GotFocus += (_, _) => { if (!disposed) activated(pane.PaneId); };
        take.Click += async (_, _) =>
        {
            if (disposed || !take.IsEnabled) return;
            activated(pane.PaneId);
            if (!disposed && selected) await Controller.TakeAsync();
            FocusTerminal();
        };
        Footer.Bind(Terminal.Feedback);
        Terminal.Input += WriteAsync;
        Terminal.ButtonsReleased += text => WritableTarget is { } target
            ? Controller.WriteAsync(text, target) : Task.CompletedTask;
        Terminal.Paste += PasteAsync;
        Terminal.FilesDropped += DropAsync;
        Terminal.TextSizeActionRequested += action => TextSizeActionHandler?.Invoke(action);
        resize = new TerminalResizeController(Controller, Terminal, ResizeTarget, 100);
        Terminal.SizeChanged += (_, _) => resize.Queue();
        Controller.Changed += Refresh;
        Controller.OutputChanged += RefreshOutput;
        SetTheme(theme);
        Refresh();
    }

    internal PaneHeader Header => header;
    internal Control ResourcesAnchor => header.ResourcesAnchor;
    internal Guid PaneId => pane.PaneId;
    internal PaneFooter Footer { get; } = new();
    internal ResourceHistoryView? PinnedResourceHistory { get; private set; }

    internal void ToggleResourceHistoryPin(ResourceHistoryMetric metric, int rangeIndex)
    {
        if (disposed) return;
        PinnedResourceHistory = AL.Desktop.PinnedResourceHistory.Toggle(terminalLayer, PinnedResourceHistory,
            metric, rangeIndex, Brush.Parse(theme.Text), Brush.Parse(theme.Muted), Brush.Parse(theme.Accent));
    }

    internal void UpdatePinnedResourceHistory(IReadOnlyList<TerminalResourceSample> samples, long now) =>
        PinnedResourceHistory?.Update(samples, now);

    internal Guid? ExpectedGeneration { get; init; }
    internal bool ConnectionEnded { get; private set; }
    internal TerminalView Terminal { get; } = new();
    private bool hasFontOverride;
    internal int? FontSizeOverride => hasFontOverride ? Terminal.TerminalFontSize : null;
    internal Action<TerminalTextSizeAction>? TextSizeActionHandler { get; set; }

    internal void ApplyTextSizeAction(TerminalTextSizeAction action, int settingsDefaultDip)
    {
        if (disposed) return;
        var size = TerminalTextSize.OverrideAfter(action, Terminal.TerminalFontSize);
        hasFontOverride = size.HasValue;
        SetFontSize(size ?? settingsDefaultDip, isOverride: size.HasValue);
        Terminal.Feedback.TextSizeChanged(Terminal.TerminalFontSize, size is null);
    }

    internal void SetFontFamily(string family)
    {
        if (disposed) return;
        var before = Terminal.GridSize;
        Terminal.SetFontFamily(family);
        if (before != Terminal.GridSize) resize.Queue();
    }

    internal void SetFontSize(int size, bool isOverride)
    {
        if (disposed || !isOverride && hasFontOverride) return;
        if (isOverride) hasFontOverride = true;
        if (Terminal.TerminalFontSize == size) return;
        Terminal.TerminalFontSize = size;
        resize.Queue();
    }

    internal SessionController Controller { get; } = new();

    internal Task ConnectAsync()
    {
        if (disposed || pane.SessionId is null || Controller.Current?.Id == pane.SessionId) return Task.CompletedTask;
        if (connecting is { IsCompleted: false }) return connecting;
        return connecting = ConnectCoreAsync();
    }

    private async Task ConnectCoreAsync()
    {
        if (!Controller.Connected) await Controller.StartAsync();
        if (!disposed && Controller.Connected && pane.SessionId is { } id) await Controller.AttachAsync(id, expectedGeneration: ExpectedGeneration);
    }

    internal void FocusTerminal()
    {
        if (!disposed) Terminal.Focus();
    }

    internal void SetDisplayName(string? name)
    {
        if (header.DisplayName == name || disposed) return;
        header.DisplayName = name;
        UpdateHeader();
    }

    internal void RefreshHeader()
    {
        if (!disposed) UpdateHeader();
    }

    internal void SetActive(bool active)
    {
        if (disposed || selected == active) return;
        selected = active;
        activation++;
        Refresh();
        UpdateBorder();
    }

    internal void SetPlaceholder(string profile, WorkspaceRestoreStatus state)
    {
        restoreOwnerChanged = state == WorkspaceRestoreStatus.OwnerChanged;
        placeholder = restoreOwnerChanged ? profile : $"{profile} · {state}";
        Refresh();
    }

    // The process is gone. Its last screen stays readable below the offer to reconnect.
    internal void ShowLostConnection(TerminalFrame? last)
    {
        ConnectionEnded = true;
        placeholder = "SSH";
        Terminal.Show(last);
        Refresh();
    }

    private void UpdateHeader() =>
        header.Update(Controller, selected, placeholder, restoreOwnerChanged, ConnectionEnded);

    internal void SetTheme(TerminalTheme value)
    {
        theme = value;
        Terminal.ColorTheme = value;
        Background = Brush.Parse(value.Background);
        header.SetTheme(value);
        Footer.SetTheme(value);
        if (reconnect is not null)
        {
            var colors = new ThemeColors(value);
            WorkspaceButtonStyle.ApplyTheme(reconnect, WorkspaceButtonVariant.Primary, colors,
                Color.Parse(value.Border), colors.Focus);
        }
        UpdateBorder();
    }

    private void UpdateBorder() => BorderBrush =
        selected ? new SolidColorBrush(new ThemeColors(theme).Focus) : Brush.Parse(theme.Border);

    private SessionTarget? WritableTarget => !disposed && selected && !Controller.Busy &&
        Controller.ActiveWriter is { } target && target.Id == pane.SessionId ? target : null;

    private void RefreshOutput()
    {
        if (!disposed && !ReferenceEquals(displayedFrame, Controller.Frame))
        {
            displayedFrame = Controller.Frame;
            Terminal.ShowLive(Controller);
            Footer.OutputArrived(Controller);
        }
    }

    private void Refresh()
    {
        if (disposed) return;
        UpdateHeader();
        RefreshOutput();
        var target = WritableTarget;
        Terminal.CanWrite = target.HasValue;
        resize.WriterChanged();
    }

    private bool InputBlocked => TopLevel.GetTopLevel(this) is TerminalWindow { BlocksTerminalInput: true };

    private Task WriteAsync(string text) => !InputBlocked && WritableTarget is { } target
        ? Controller.WriteAsync(text, target) : Task.CompletedTask;

    private Task PasteAsync()
    {
        if (InputBlocked || WritableTarget is not { } target) return Task.CompletedTask;
        var origin = activation;
        return TerminalPaste.RunAsync(Terminal, Controller, target,
            () => !InputBlocked && origin == activation && WritableTarget == target,
            message => (TopLevel.GetTopLevel(this) as INoticeWindow)?.Notify(message, NoticeSeverity.Failure));
    }

    private Task DropAsync(IReadOnlyList<string> paths) => TerminalDrop.RunAsync(Terminal, Controller,
        (TopLevel.GetTopLevel(this) as TerminalWindow)?.DropBlocker, paths,
        () =>
        {
            if (WritableTarget is not { } target) return null;
            var origin = activation;
            return (target, () => !InputBlocked && origin == activation && WritableTarget == target);
        }, message => (TopLevel.GetTopLevel(this) as INoticeWindow)?.Notify(message, NoticeSeverity.Failure));

    private SessionTarget? ResizeTarget() =>
        Terminal.IsEffectivelyVisible && Terminal.Bounds.Width > 0 && Terminal.Bounds.Height > 0
            ? WritableTarget : null;

    public ValueTask DisposeAsync()
    {
        if (disposal is not null) return new ValueTask(disposal);
        disposed = true;
        if (PinnedResourceHistory is { } history)
        {
            terminalLayer.Children.Remove(history);
            PinnedResourceHistory = null;
        }
        Terminal.CanWrite = false;
        resize.Dispose();
        Controller.Changed -= Refresh;
        Controller.OutputChanged -= RefreshOutput;
        disposal = Controller.DisposeAsync().AsTask();
        return new ValueTask(disposal);
    }
}
