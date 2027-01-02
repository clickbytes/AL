using Avalonia.Controls;
using Avalonia.Input;

namespace AL.Desktop;

internal sealed class AssistantUiBindings(TerminalWindow ui)
{
    internal Border assistantDockHost = null!;

    private AskOverlay Ask => field ??= new(new VoiceDialogHost(ui, ui.Dialogs), ui.Seen, ui.Seen, ui.brushes, ui.Navigate,
        new AskDock(() => assistantDockHost, () => ui.Toolbar.inspectorDock.IsVisible && ui.Panels.rightDock.Shows(DockToolIds.Assistant),
            () => ui.Toolbar.SetInspector(false), () =>
            {
                if (ui.tools.IsVisible) ui.tools.ReturnToTerminal();
                ui.Panels.ShowAssistantDock();
            }), AskTargetChanged);

    private WindowAssistant WindowAssistant => field ??= new(ui.Services.Assistant, ui.Services.Accounts,
        ui.Services.Voice, ui.Services.Stores, ui.Seen, ui.Dialogs, ui.Notices, ui.Seen, Ask, ui.parts.Tools.AssistantPanes,
        () => ui.SessionsUi.NewProjectAsync());

    internal AssistantPanel? assistant => Ask.Editor;
    internal QuickAskSurface quickAsk => Ask.Surface;
    internal bool QuickAskVisible => Ask.Visible;
    internal string AskInputTarget => assistant?.InputTarget ?? "Ask AL · Esc to return";
    private void AskTargetChanged() => ui.surfaces.AskTargetChanged();
    internal bool ReducedVoiceEffects => ui.AppearanceUi.currentAppearance?.ReducedEffects == true;
    internal VoiceRecordingBorder AssistantRecordingBorder() => new(ui.AppearanceUi.committedTheme.IsLight, ReducedVoiceEffects);

    internal void SetAskRecording(VoiceRecordingBorder? border) => Ask.SetRecording(border);

    internal Control BuildQuickAsk(Control workspace)
    {
        if (ui.AppearanceUi.currentAppearance is { } appearance) quickAsk.ApplyAppearance(appearance);
        return Ask.Attach(workspace, ui.statusBar.Ask);
    }

    internal Control BuildAssistantPage()
    {
        var origins = new AssistantOrigins(ui.Services.Assistant, ui.Seen, ui.Notices, ui.Seen, ui.Services.Stores,
            ui.parts.Terminals.History, ui.tools, () => Ask.Dismiss(restoreFocus: false));
        var sources = new AssistantSources(ui.Services.Assistant, ui.Dialogs, ui.Notices, ui.Seen, origins.ShowAgentAsync,
            origins.ShowPaneAsync, (text, revision) =>
                ui.FileTools.SendToAsync(new Handoff(text, StillAllowed: () => ui.Services.Assistant.Revision == revision)));
        ui.Opened += (_, _) => WindowAssistant.Connect();
        ui.Closed += (_, _) => WindowAssistant.Disconnect();
        return WindowAssistant.Create(ui.Seen, sources, new AssistantLook(ui.Text, ui.Muted, ui.Accent, ui.AppearanceUi.ThemeBorder, ui.AppearanceUi.ThemeAlert, ui.brushes.Background),
            mark => AskLauncher.Update(ui.statusBar.Ask, mark), AskTargetChanged);
    }

    internal bool HandleAssistantInput(KeyEventArgs e) =>
        !ui.palette.IsVisible && !ui.alcPanel.IsVisible && !ui.search.IsVisible &&
        Ask.Handle(e, ui.InputUi.bindings.Matches(WorkspaceActionIds.AskAssistant, e.Key, e.KeyModifiers));
    internal void DismissQuickAsk(bool restoreFocus = true) => Ask.Dismiss(restoreFocus);
    internal Task OpenAssistantAsync() => Ask.OpenAsync();
    internal Task OpenAssistantDockAsync() => Ask.InDockAsync();
    internal Task ConfigureAssistantAsync() => WindowAssistant.ConfigureAsync(false);
    internal Task ShowAssistantSettingsAsync(bool voiceFirst) => WindowAssistant.ConfigureAsync(voiceFirst);

    internal Task<bool> ReviewAssistantTextAsync(string title, string text, string? action) =>
        AssistantReview.ShowAsync(ui.Dialogs, title, text, action);


    private VoiceTranscription? speech;
    private VoiceTranscription Speech => speech ??= new(ui.Seen, ui.Seen, ui.Seen, ui.Notices, new VoiceDialogHost(ui, ui.Dialogs),
        ui.Seen, new(() => ui.BlocksTerminalInput, CaptureSpeechPane, () => ui.PaneUi.ActivePane ?? ui.PaneUi.emptySurface,
            () => VoiceProcess.Installed ? ui.InputUi.bindings[WorkspaceActionIds.SpeechToText] : null));

    private Func<bool> CaptureSpeechPane()
    {
        var current = CaptureToolPane();
        var enabled = ui.Options.Features.Capture(DesktopFeature.Stt);
        return () => enabled() && current();
    }

    internal Func<bool> CaptureToolPane()
    {
        var target = ui.InputUi.CaptureCommandTarget(ui.InputUi.ActiveViewId);
        return () => ui.InputUi.CommandBlocker(target) is null;
    }

    private Button? voiceLauncher;

    internal void ApplyFeatures(DesktopFeatures features)
    {
        ui.statusBar.Ask.IsVisible = features.IsEnabled(DesktopFeature.AskAl);
        if (voiceLauncher is not null) voiceLauncher.IsVisible = features.IsEnabled(DesktopFeature.Stt);
        if (!features.IsEnabled(DesktopFeature.Stt))
        {
            speech?.Disable();
            ui.Services.Voice.Stop();
        }
        WindowAssistant.SetFeatures(features);
    }

    internal Button BuildVoiceButton()
    {
        var button = ui.Toolbar.ChromeButton(WorkspaceIcon.Microphone, "VoicePrompt", VoiceButton.Hint);
        ui.InputUi.HintShortcut(button, VoiceButton.Hint, WorkspaceActionIds.SpeechToText);
        return voiceLauncher = VoiceButton.Configure(button, ui.brushes, () => TranscribeAsync(startImmediately: true));
    }

    // Indirect commands open the editor. Only the button and direct shortcut request capture.
    internal Task OpenVoiceAsync() => TranscribeAsync(startImmediately: false);

    internal Task TranscribeAsync(bool startImmediately, bool fromShortcut = false) =>
        ui.settings.Current.IsEnabled(DesktopFeature.Stt)
            ? Speech.RunAsync(startImmediately, fromShortcut) : Task.CompletedTask;
}
