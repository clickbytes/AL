using Avalonia.Controls;
using Avalonia.Input;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private Border assistantDockHost = null!;
    private AskOverlay Ask => field ??= new(new VoiceDialogHost(this, Dialogs), Seen, Seen, brushes, Navigate,
        new AskDock(() => assistantDockHost, () => inspectorDock.IsVisible && rightDock.Shows(DockToolIds.Assistant),
            () => SetInspector(false), () =>
            {
                if (tools.IsVisible) tools.ReturnToTerminal();
                ShowAssistantDock();
            }), AskTargetChanged);

    private WindowAssistant WindowAssistant => field ??= new(Services.Assistant, Services.Accounts,
        Services.Voice, Services.Stores, Seen, Dialogs, Notices, Seen, Ask, parts.Tools.AssistantPanes);
    private AssistantPanel? assistant => Ask.Editor;
    private QuickAskSurface quickAsk => Ask.Surface;
    private bool QuickAskVisible => Ask.Visible;
    internal string AskInputTarget => assistant?.InputTarget ?? "Ask AL · Esc to return";
    private void AskTargetChanged() => surfaces.AskTargetChanged();
    internal bool ReducedVoiceEffects => currentAppearance?.ReducedEffects == true;
    internal VoiceRecordingBorder AssistantRecordingBorder() => new(committedTheme.IsLight, ReducedVoiceEffects);
    internal void SetAskRecording(VoiceRecordingBorder? border) => Ask.SetRecording(border);

    private Control BuildQuickAsk(Control workspace)
    {
        if (currentAppearance is { } appearance) quickAsk.ApplyAppearance(appearance);
        return Ask.Attach(workspace, statusBar.Ask);
    }

    private Control BuildAssistantPage()
    {
        var origins = new AssistantOrigins(Services.Assistant, Seen, Notices, Seen, Services.Stores,
            parts.Terminals.History, tools, () => Ask.Dismiss(restoreFocus: false));
        var sources = new AssistantSources(Services.Assistant, Dialogs, Notices, Seen, origins.ShowAgentAsync,
            origins.ShowPaneAsync, (text, revision) =>
                SendToAsync(new Handoff(text, StillAllowed: () => Services.Assistant.Revision == revision)));
        Opened += (_, _) => WindowAssistant.Connect();
        Closed += (_, _) => WindowAssistant.Disconnect();
        return WindowAssistant.Create(Seen, sources, new AssistantLook(Text, Muted, Accent, ThemeBorder, ThemeAlert),
            mark => AskLauncher.Update(statusBar.Ask, mark), AskTargetChanged);
    }

    private bool HandleAssistantInput(KeyEventArgs e) =>
        !palette.IsVisible && !alcPanel.IsVisible && !search.IsVisible &&
        Ask.Handle(e, bindings.Matches(WorkspaceActionIds.AskAssistant, e.Key, e.KeyModifiers));

    internal void DismissQuickAsk(bool restoreFocus = true) => Ask.Dismiss(restoreFocus);
    private Task OpenAssistantAsync() => Ask.OpenAsync();
    internal Task OpenAssistantDockAsync() => Ask.InDockAsync();
    internal Task ConfigureAssistantAsync() => WindowAssistant.ConfigureAsync(false);
    private Task ShowAssistantSettingsAsync(bool voiceFirst) => WindowAssistant.ConfigureAsync(voiceFirst);
    internal Task<bool> ReviewAssistantTextAsync(string title, string text, string? action) =>
        AssistantReview.ShowAsync(Dialogs, title, text, action);
}
