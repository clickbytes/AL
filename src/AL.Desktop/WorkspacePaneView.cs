using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.Threading;

namespace AL.Desktop;

internal sealed class WorkspacePaneView : Border, IAsyncDisposable
{
    private readonly WorkspacePane pane;
    private readonly Button take = new() { Content = "Take control" };
    private readonly PaneHeader header;
    private readonly DispatcherTimer resizeTimer = new() { Interval = TimeSpan.FromMilliseconds(100) };
    private TerminalFrame? displayedFrame;
    private SessionTarget? resizeOwner;
    private ((int Columns, int Rows) Grid, SessionTarget Target, long Activation)? pendingResize;
    private Task? connecting;
    private Task? disposal;
    private bool disposed;
    private bool selected;
    private long activation;
    private TerminalTheme theme;
    private string? placeholder;
    private bool restoreOwnerChanged;

    internal WorkspacePaneView(WorkspacePane pane, Action<Guid> activated, TerminalTheme theme)
    {
        this.pane = pane;
        this.theme = theme;
        ClipToBounds = true;
        BorderThickness = new Thickness(1);
        header = new PaneHeader(take);
        DockPanel.SetDock(header, Dock.Top);
        Child = new DockPanel { Children = { header, Terminal } };

        AutomationProperties.SetName(Terminal, "Terminal pane");
        GotFocus += (_, _) => { if (!disposed) activated(pane.PaneId); };
        take.Click += async (_, _) =>
        {
            if (disposed || !take.IsEnabled) return;
            activated(pane.PaneId);
            if (!disposed && selected) await Controller.TakeAsync();
            FocusTerminal();
        };
        Terminal.Input += WriteAsync;
        Terminal.Paste += async () => await PasteAsync();
        Terminal.SizeChanged += (_, _) => QueueResize();
        resizeTimer.Tick += async (_, _) => await ResizeAsync();
        Controller.Changed += Refresh;
        Controller.OutputChanged += RefreshOutput;
        SetTheme(theme);
        Refresh();
    }

    internal PaneHeader Header => header;
    internal bool IsHeaderAction(Visual source) => header.IsAction(source);

    internal Guid? ExpectedGeneration { get; init; }
    internal TerminalView Terminal { get; } = new();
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
        header.Update(Controller, selected, placeholder, restoreOwnerChanged);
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

    internal void SetTheme(TerminalTheme value)
    {
        theme = value;
        Terminal.ColorTheme = value;
        Background = Brush.Parse(value.Background);
        header.SetTheme(value);
        UpdateBorder();
    }

    private void UpdateBorder() => BorderBrush = Brush.Parse(selected ? theme.Accent : theme.Border);

    private SessionTarget? WritableTarget => !disposed && selected && !Controller.Busy &&
        Controller.ActiveWriter is { } target && target.Id == pane.SessionId ? target : null;

    private void RefreshOutput()
    {
        if (!disposed && !ReferenceEquals(displayedFrame, Controller.Frame))
        {
            displayedFrame = Controller.Frame;
            Terminal.Show(displayedFrame);
        }
    }

    private void Refresh()
    {
        if (disposed) return;
        header.Update(Controller, selected, placeholder, restoreOwnerChanged);
        RefreshOutput();
        var target = WritableTarget;
        Terminal.CanWrite = target.HasValue;
        if (target != resizeOwner)
        {
            resizeOwner = target;
            QueueResize();
        }
    }

    private bool InputBlocked => TopLevel.GetTopLevel(this) is TerminalWindow { BlocksTerminalInput: true };

    private Task WriteAsync(string text) => !InputBlocked && WritableTarget is { } target
        ? Controller.WriteAsync(text, target) : Task.CompletedTask;

    private async Task PasteAsync()
    {
        if (InputBlocked || WritableTarget is not { } target || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
        var origin = activation;
        try
        {
            var source = await clipboard.TryGetTextAsync();
            if (InputBlocked || string.IsNullOrEmpty(source) || origin != activation || WritableTarget != target) return;
            var clean = TerminalInput.CleanPaste(source);
            if (clean.Length == 0) return;
            if (clean.Contains('\n'))
            {
                Controller.SetMessage("Multiple lines were not pasted. Paste one line at a time in this pane.");
                return;
            }
            var text = Controller.Frame?.BracketedPaste == true ? "\u001b[200~" + clean + "\u001b[201~" : clean;
            await Controller.WriteAsync(text, target);
        }
        catch (Exception exception)
        {
            if (origin == activation && WritableTarget == target) Controller.SetMessage(exception.Message);
        }
    }

    private void QueueResize()
    {
        resizeTimer.Stop();
        pendingResize = null;
        if (WritableTarget is not { } target || !Terminal.IsEffectivelyVisible ||
            Terminal.Bounds.Width <= 0 || Terminal.Bounds.Height <= 0) return;
        pendingResize = (Terminal.GridSize, target, activation);
        resizeTimer.Start();
    }

    private async Task ResizeAsync()
    {
        resizeTimer.Stop();
        var request = pendingResize;
        pendingResize = null;
        if (request is { } resize && resize.Activation == activation && WritableTarget == resize.Target)
            await Controller.ResizeAsync(resize.Grid, resize.Target);
    }

    public ValueTask DisposeAsync()
    {
        if (disposal is not null) return new ValueTask(disposal);
        disposed = true;
        Terminal.CanWrite = false;
        resizeTimer.Stop();
        pendingResize = null;
        Controller.Changed -= Refresh;
        Controller.OutputChanged -= RefreshOutput;
        disposal = Controller.DisposeAsync().AsTask();
        return new ValueTask(disposal);
    }
}
