using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private QuickAskSurface? quickAsk;
    private Border assistantDockHost = null!;
    private Key? heldAskKey;
    private bool QuickAskVisible => quickAsk?.IsVisible == true;
    internal string AskInputTarget => assistant?.InputTarget ?? "Ask AL · Esc to return";
    internal void UpdateAskInputTarget()
    {
        if (QuickAskVisible) RefreshInputTarget();
    }
    internal bool WarmAssistantVoice => !isDiagnostic;
    internal void UpdateAskLauncher(string? mark)
    {
        var launcher = statusBar.Ask;
        var caption = mark switch
        {
            "…" => "Ask AL …",
            "✓" => "Ask AL ✓",
            "!" => "Ask AL !",
            _ => "Ask AL"
        };
        if (launcher.Content as string == caption) return;
        launcher.Content = caption;
        AutomationProperties.SetName(launcher, mark switch
        {
            "…" => "Ask AL · Question in progress",
            "✓" => "Ask AL · Answer ready",
            "!" => "Ask AL · Review result",
            _ => "Ask AL"
        });
    }

    internal void AssistantFinished(string message, NoticeSeverity severity) =>
        Notify(message, severity, new NoticeAction("View", () =>
            {
                if (CommandsAvailable) OpenAssistant(shortcut: false, listen: false);
                return Task.CompletedTask;
            }));
    internal bool ReducedVoiceEffects => currentAppearance?.ReducedEffects == true;
    internal VoiceRecordingBorder AssistantRecordingBorder() => new(committedTheme.IsLight, ReducedVoiceEffects);
    internal void SetAskRecording(VoiceRecordingBorder? border)
    {
        if (quickAsk is null) return;
        quickAsk.BorderBrush = border?.BorderBrush ?? ThemeBorder;
        quickAsk.BorderThickness = new Thickness(border is null ? 1 : 2);
    }

    private QuickAskSurface BuildQuickAsk(Control workspace)
    {
        var popup = quickAsk = new QuickAskSurface(Surface, ThemeBorder);
        if (currentAppearance is { } appearance) popup.ApplyAppearance(appearance);
        void Fit()
        {
            var bottom = WorkspaceStyle.BarHeight + 12;
            popup.Margin = new Thickness(12, 12, 12, bottom);
            popup.Width = Math.Clamp(workspace.Bounds.Width - 24, 1, 414);
            popup.MaxHeight = Math.Max(1, workspace.Bounds.Height - bottom - 12);
        }
        workspace.SizeChanged += (_, _) => Fit();
        workspace.AddHandler(PointerPressedEvent, (_, e) =>
        {
            if (!popup.IsVisible || e.Source is not Visual source ||
                source == statusBar.Ask || statusBar.Ask.IsVisualAncestorOf(source)) return;
            DismissQuickAsk();
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        AddHandler(KeyUpEvent, (_, e) =>
        {
            if (heldAskKey != e.Key) return;
            heldAskKey = null;
            assistant?.ReleaseShortcut();
            e.Handled = true;
        }, RoutingStrategies.Tunnel, handledEventsToo: true);
        Deactivated += (_, _) => heldAskKey = null;
        return popup;
    }

    private bool HandleAssistantInput(KeyEventArgs e)
    {
        if (palette.IsVisible || alcPanel.IsVisible || search.IsVisible) return false;
        if (heldAskKey == e.Key || bindings.Matches(WorkspaceActionIds.AskAssistant, e.Key, e.KeyModifiers))
        {
            e.Handled = true;
            if (heldAskKey is null && CommandsAvailable && assistant is not null)
            {
                heldAskKey = e.Key;
                OpenAssistant(shortcut: true);
            }
            return true;
        }
        if (!QuickAskVisible) return false;
        // Let the editor and its buttons receive input without invoking workspace shortcuts.
        if (e.Key == Key.Escape && e.KeyModifiers == KeyModifiers.None)
        {
            e.Handled = true;
            if (assistant?.CancelPending() != true) DismissQuickAsk();
        }
        return true;
    }

    private Task OpenAssistantAsync()
    {
        OpenAssistant(shortcut: false);
        return Task.CompletedTask;
    }

    private void OpenAssistant(bool shortcut, bool listen = true)
    {
        if (closing || quickAsk is null || assistant is null) return;
        var opening = !QuickAskVisible && !(inspectorDock.IsVisible && rightDock.Shows(AL.Workspaces.WorkspaceDockView.Assistant));
        if (opening) FloatAssistant();
        else FocusAssistant();
        assistant.FocusQuestion();
        if (listen) assistant.ActivateVoice(shortcut, opening);
    }

    internal void FloatAssistant()
    {
        if (closing || quickAsk is null || assistant is null || QuickAskVisible) return;
        if (inspectorDock.IsVisible && rightDock.Shows(AL.Workspaces.WorkspaceDockView.Assistant))
            SetInspector(false);
        assistantDockHost.Child = null;
        quickAsk.Reveal(assistant);
        assistant.SetFloating(true);
        RefreshInputTarget();
        FocusAssistant();
    }

    private void FocusAssistant()
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (!closing && assistant?.IsEffectivelyVisible == true && !AlDialogHost.For(this).IsOpen)
                assistant.FocusQuestion();
        }, DispatcherPriority.Input);
    }

    internal void DismissQuickAsk(bool restoreFocus = true)
    {
        if (!QuickAskVisible || assistant is null) return;
        assistant.CancelPending(keepAnswer: true);
        ReturnAssistantToDock();
        if (restoreFocus) RestoreWorkspaceFocus();
    }

    private void ReturnAssistantToDock()
    {
        if (!QuickAskVisible || assistant is null) return;
        quickAsk!.Release();
        assistantDockHost.Child = assistant;
        assistant.SetFloating(false);
        assistant.SyncLauncher();
        RefreshInputTarget();
    }

    internal Task OpenAssistantDockAsync()
    {
        if (closing) return Task.CompletedTask;
        ReturnAssistantToDock();
        if (tools.IsVisible) tools.ReturnToTerminal();
        ShowAssistantDock();
        FocusAssistant();
        return Task.CompletedTask;
    }
}
