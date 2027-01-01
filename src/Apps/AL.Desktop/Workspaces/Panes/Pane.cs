using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed class Pane : Border, IAsyncDisposable
{
    private readonly WorkspacePane pane;
    private readonly InputScopes? scopes;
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
    private EndedPaneBar? ended;
    private readonly Grid terminalLayer = new();
    private PanePreview? preview;
    private string? fontFamily;
    // The host that the pane was attached to and whether it typed there, for taking its terminal up again.
    private Guid attached;
    private bool typed;
    private bool lost;
    // The terminal of the pane as the window last heard of it.
    private (Guid? Id, bool? Exited, bool CanWrite, bool Connected) told;

    /// <param name="scopes">Who holds the keys of its window. Only a view that stands on its own has none: a
    /// window that forgot to pass them would type into its terminals behind a dialog.</param>
    internal Pane(WorkspacePane pane, Action<Guid> activated, TerminalTheme theme, InputScopes? scopes,
        PaneAgents agents)
    {
        this.pane = pane;
        this.scopes = scopes;
        this.theme = theme;
        ClipToBounds = true;
        BorderThickness = new Thickness(1);
        header = new PaneHeader(agents, take);
        ToolTip.SetTip(take, "Take input control from the current client.");
        header.TrackKeyboardFocus(Terminal);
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
        Controller.Changed += Follow;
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

    /// <summary>Opens or closes the read-only picture beside the terminal. True when it is open.</summary>
    internal bool TogglePreview()
    {
        if (disposed) return false;
        if (preview is not null)
        {
            preview.Remove();
            preview = null;
            return false;
        }
        preview = new PanePreview(terminalLayer, theme, fontFamily);
        preview.Show(Terminal.TerminalFontSize, displayedFrame);
        return true;
    }

    internal Guid? ExpectedGeneration { get; init; }
    internal bool ConnectionEnded => ended?.Ended.Role == EndedPaneRule.LostSshRole;
    /// <summary>What the bar of this pane says, or null without a bar.</summary>
    internal string? EndedText => ended?.Ended.Text;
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
        fontFamily = family;
        Terminal.SetFontFamily(family);
        preview?.SetFontFamily(family);
        if (before != Terminal.GridSize) resize.Queue();
    }

    internal void SetFontSize(int size, bool isOverride)
    {
        if (disposed || !isOverride && hasFontOverride) return;
        if (isOverride) hasFontOverride = true;
        if (Terminal.TerminalFontSize == size) return;
        Terminal.TerminalFontSize = size;
        preview?.Show(size, displayedFrame);
        resize.Queue();
    }

    internal SessionController Controller { get; } = new() { ListsByItself = false };

    /// <summary>
    /// A change that the window has to show: any of a pane on screen, and of a pane off screen only one of its
    /// terminal or connection.
    /// </summary>
    internal event Action? StateChanged;

    private bool OnScreen => TopLevel.GetTopLevel(this) is not null;

    /// <summary>The view with the latest frame, for a reader of a pane that may be off screen.</summary>
    internal TerminalView Latest()
    {
        ShowFrame();
        return Terminal;
    }

    /// <summary>Why the pane has no connection, when it has none.</summary>
    internal string? Refusal => Controller.Connected ? null : Controller.Message;

    internal Task ConnectAsync()
    {
        if (disposed || pane.SessionId is null || Controller.Current?.Id == pane.SessionId) return Task.CompletedTask;
        if (connecting is { IsCompleted: false }) return connecting;
        return connecting = ConnectCoreAsync();
    }

    private async Task ConnectCoreAsync()
    {
        if (!Controller.Connected) await Controller.StartAsync();
        if (!disposed && Controller.Connected && pane.SessionId is { } id)
            await Controller.AttachAsync(id, expectedGeneration: attached != default ? attached : ExpectedGeneration);
    }

    /// <summary>Takes the terminal up again when the connection's own attempt to get it back failed.</summary>
    internal void Revive()
    {
        if (!disposed && lost && ended is null) _ = UiCommand.RunAsync(ReviveAsync, "Reconnect terminal pane");
    }

    private async Task ReviveAsync()
    {
        var claim = typed;
        await ConnectAsync();
        // The host may free the earlier right to write only a moment later.
        if (!disposed && claim) await RestoredControl.ClaimAsync([(Controller, selected)]);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Revive();
        // What the pane did not draw while off screen, and what it could not tell its terminal.
        ShowFrame();
        resize.WriterChanged();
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
        if (active) Revive();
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

    /// <summary>The pane has no process. Its last screen stays readable below the offer of what to do next.</summary>
    internal void ShowEnded(TerminalFrame? last, EndedPaneBar bar, string? label = null)
    {
        var body = (DockPanel)Child!;
        if (ended is not null) body.Children.Remove(ended);
        ended = bar;
        bar.SetTheme(theme);
        DockPanel.SetDock(bar, Dock.Top);
        body.Children.Insert(body.Children.IndexOf(terminalLayer), bar);
        if (label is not null) placeholder = label;
        if (last is not null) Terminal.Show(last);
        Refresh();
    }

    private void UpdateHeader() =>
        header.Update(Controller, selected, placeholder, restoreOwnerChanged, ended?.Ended.Role);

    internal void SetTheme(TerminalTheme value)
    {
        theme = value;
        Terminal.ColorTheme = value;
        Background = Brush.Parse(value.Background);
        header.SetTheme(value);
        preview?.SetTheme(value);
        Footer.SetTheme(value);
        ended?.SetTheme(value);
        UpdateBorder();
    }

    private void UpdateBorder() => BorderBrush =
        selected ? new SolidColorBrush(new ThemeColors(theme).Focus) : Brush.Parse(theme.Border);

    // Holding the writer lease is what sizes a terminal. Typing into it also needs the pane to be selected.
    private SessionTarget? HeldTarget => !disposed && !Controller.Busy &&
        Controller.ActiveWriter is { } target && target.Id == pane.SessionId ? target : null;

    private SessionTarget? WritableTarget => selected ? HeldTarget : null;

    // A pane that no one sees takes only the latest frame, when it is shown.
    private void RefreshOutput()
    {
        if (OnScreen) ShowFrame();
    }

    private void ShowFrame()
    {
        if (!disposed && !ReferenceEquals(displayedFrame, Controller.Frame))
        {
            displayedFrame = Controller.Frame;
            Terminal.ShowLive(Controller);
            preview?.Show(Terminal.TerminalFontSize, displayedFrame);
            Footer.OutputArrived(Controller);
        }
    }

    private void Follow()
    {
        // Only a connection that was lost is taken up again: a pane that left its terminal stays away from it.
        if (!Controller.Connected) lost = attached != default;
        else if (!Controller.Reconnecting && Controller.Current is { } live && live.Id == pane.SessionId)
            (attached, typed, lost) = (Controller.Generation, live.CanWrite, false);
        Refresh();
        var now = (Controller.Current?.Id, Controller.Current?.Exited, Controller.CanWrite, Controller.Connected);
        var changed = now != told;
        told = now;
        if (changed || OnScreen) StateChanged?.Invoke();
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

    private bool InputBlocked => scopes is { TerminalHasKeys: false };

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
        scopes?.DropRefusal, paths,
        () =>
        {
            if (WritableTarget is not { } target) return null;
            var origin = activation;
            return (target, () => !InputBlocked && origin == activation && WritableTarget == target);
        }, message => (TopLevel.GetTopLevel(this) as INoticeWindow)?.Notify(message, NoticeSeverity.Failure));

    private SessionTarget? ResizeTarget() =>
        Terminal.IsEffectivelyVisible && Terminal.Bounds.Width > 0 && Terminal.Bounds.Height > 0
            ? HeldTarget : null;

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
        Controller.Changed -= Follow;
        Controller.OutputChanged -= RefreshOutput;
        disposal = Controller.DisposeAsync().AsTask();
        return new ValueTask(disposal);
    }
}
