using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace AL.Desktop;

/// <summary>Moves one editor between its dock and popup without starting a second voice session.</summary>
internal sealed class AskOverlay(IVoiceDialogHost host, IWindowLife life, ICommandRunner commands,
    ThemeBrushes brushes, INavigator navigation, AskDock dock, Action inputChanged)
{
    private Key? held;
    internal bool Enabled { get; set; } = true;
    private Control? workspace;
    private Control? launcher;
    internal QuickAskSurface Surface { get; } = new(brushes.Surface, brushes.Border);
    internal bool Visible => Surface.IsVisible;
    internal AssistantPanel? Editor { get; set; }

    internal Control Attach(Control workspace, Control launcher)
    {
        var layer = Surface.CreateLayer();
        this.workspace = workspace;
        this.launcher = launcher;
        workspace.AddHandler(InputElement.PointerPressedEvent, Outside, RoutingStrategies.Tunnel, handledEventsToo: true);
        host.KeyReleased += Released;
        host.Deactivated += Deactivated;
        return layer;
    }

    private void Outside(object? sender, PointerPressedEventArgs e)
    {
        if (!Visible || e.Source is not Visual source ||
            source == launcher || launcher?.IsVisualAncestorOf(source) == true) return;
        Dismiss();
    }

    internal void Detach()
    {
        workspace?.RemoveHandler(InputElement.PointerPressedEvent, Outside);
        workspace = launcher = null;
        host.KeyReleased -= Released;
        host.Deactivated -= Deactivated;
        held = null;
    }

    private void Deactivated(object? sender, EventArgs e) => held = null;

    private void Released(object? sender, KeyEventArgs e)
    {
        if (held != e.Key) return;
        held = null;
        Editor?.ReleaseShortcut();
        e.Handled = true;
    }

    internal bool Handle(KeyEventArgs e, bool shortcut)
    {
        if (!Enabled) { held = null; return false; }
        if (held == e.Key || shortcut)
        {
            e.Handled = true;
            if (held is null && commands.Available && Editor is not null)
            {
                held = e.Key;
                Open(shortcut: true);
            }
            return true;
        }
        if (!Visible) return false;
        // Keep ordinary keystrokes inside the editor without invoking a workspace shortcut.
        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
        {
            e.Handled = true;
            if (Editor?.CancelPending() != true) Dismiss();
        }
        return true;
    }

    internal Task OpenAsync()
    {
        Open(shortcut: false);
        return Task.CompletedTask;
    }

    internal void Open(bool shortcut, bool listen = true)
    {
        if (!Enabled || life.Ending || Editor is not { } editor) return;
        var opening = !Visible;
        if (opening) Reveal(editor);
        else Focus();
        editor.FocusQuestion();
        if (listen) editor.ActivateVoice(shortcut, opening);
    }

    internal void Float()
    {
        if (!Enabled || life.Ending || Visible || Editor is not { } editor) return;
        if (dock.Shown()) dock.Hide();
        Reveal(editor);
    }

    private void Reveal(AssistantPanel editor)
    {
        dock.Host().Child = dock.Shown()
            ? new TextBlock { Text = "Ask AL is open in the popup.", Foreground = brushes.Muted, Margin = new Thickness(8) }
            : null;
        Surface.Reveal(editor);
        editor.SetFloating(true);
        inputChanged();
        Focus();
    }

    private void Focus() => Dispatcher.UIThread.Post(() =>
    {
        if (!life.Ending && Editor?.IsEffectivelyVisible == true && !host.Dialogs.IsOpen)
            Editor.FocusQuestion();
    }, DispatcherPriority.Input);

    internal void Dismiss(bool restoreFocus = true)
    {
        if (!Visible || Editor is null) return;
        Editor.CancelPending(keepAnswer: true);
        ReturnEditor();
        if (restoreFocus) navigation.RestoreFocus();
    }

    private void ReturnEditor()
    {
        if (!Visible || Editor is null) return;
        Surface.Release();
        dock.Host().Child = Editor;
        Editor.SetFloating(false);
        Editor.SyncLauncher();
    }

    internal Task InDockAsync()
    {
        if (!Enabled || life.Ending) return Task.CompletedTask;
        ReturnEditor();
        dock.Show();
        Focus();
        return Task.CompletedTask;
    }

    internal void SetRecording(VoiceRecordingBorder? border)
    {
        Surface.BorderBrush = border?.BorderBrush ?? brushes.Border;
        Surface.BorderThickness = new Thickness(border is null ? 1 : 2);
    }
}

internal sealed record AskDock(Func<Border> Host, Func<bool> Shown, Action Hide, Action Show);
