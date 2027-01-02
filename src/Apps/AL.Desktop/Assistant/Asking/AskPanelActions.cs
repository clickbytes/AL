namespace AL.Desktop;

/// <summary>Commands offered by the popup and dock. The editor stays the same when its location changes.</summary>
internal sealed record AskPanelActions(Action<string?> UpdateAskLauncher, Action<string, NoticeSeverity> AssistantFinished,
    Func<Task> ConfigureAssistantAsync, Func<Task> SetupProjectsAsync, Action FloatAssistant, Action DismissQuickAsk, Func<Task> OpenAssistantDockAsync,
    Action UpdateAskInputTarget, Action<bool> SetCaptureLayout);

/// <summary>Input eligibility and recording feedback for the window containing the speech controls.</summary>
internal interface IAskVoiceHost
{
    bool IsActive { get; }
    bool DialogOpen { get; }
    event EventHandler? Deactivated;
    bool ReducedVoiceEffects { get; }
    void PrepareVoice();
    IVoiceSource CreateVoiceSource();
    VoiceRecordingBorder AssistantRecordingBorder();
    void SetAskRecording(VoiceRecordingBorder? border);
}
