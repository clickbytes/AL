namespace AL.Desktop;

/// <summary>Own the registration of a single editor for the lifetime of its window.</summary>
internal sealed class WindowAssistant(AssistantService service, AgentAccounts accounts, VoiceServices devices,
    WorkspaceStores stores, IWindowLife life, IDialogs dialogs, INotices notices, ICommandRunner commands,
    AskOverlay popup, AssistantPanes panes)
{
    internal AssistantPanel Create(IAskVoiceHost voice, AssistantSources sources, AssistantLook look,
        Action<string?> mark, Action inputChanged)
    {
        var actions = new AskPanelActions(mark, Finished, () => ConfigureAsync(false), popup.Float,
            () => popup.Dismiss(), popup.InDockAsync, () => { if (popup.Visible) inputChanged(); });
        return popup.Editor = new AssistantPanel(voice, actions, sources, service, accounts, look);
    }

    internal void Connect()
    {
        service.Register(this, panes.Capture);
        popup.Editor!.Connect();
    }

    internal void Disconnect()
    {
        popup.Detach();
        popup.Editor!.Disconnect();
        service.Release(this);
    }

    internal async Task ConfigureAsync(bool voiceFirst)
    {
        var projects = await Task.Run(() => stores.Projects().Load());
        if (life.Ending || dialogs.IsOpen) return;
        await new AssistantSettings(dialogs, service, accounts, devices, projects, voiceFirst).ShowAsync();
    }

    private void Finished(string message, NoticeSeverity severity) =>
        notices.Post(message, severity, new NoticeAction("View", () =>
        {
            if (commands.Available) popup.Open(shortcut: false, listen: false);
            return Task.CompletedTask;
        }));
}
