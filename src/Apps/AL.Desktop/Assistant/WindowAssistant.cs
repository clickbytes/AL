namespace AL.Desktop;

/// <summary>Own the registration of a single editor for the lifetime of its window.</summary>
internal sealed class WindowAssistant(AssistantService service, AgentAccounts accounts, VoiceServices devices,
    WorkspaceStores stores, IWindowLife life, IDialogs dialogs, INotices notices, ICommandRunner commands,
    AskOverlay popup, AssistantPanes panes, Func<Task> newProject)
{
    internal AssistantPanel Create(IAskVoiceHost voice, AssistantSources sources, AssistantLook look,
        Action<string?> mark, Action inputChanged)
    {
        var actions = new AskPanelActions(mark, Finished, () => ConfigureAsync(false),
            () => ConfigureAsync(false, setupProjects: true), popup.Float,
            () => popup.Dismiss(), popup.InDockAsync, () => { if (popup.Visible) inputChanged(); },
            popup.Surface.SetCaptureLayout);
        return popup.Editor = new AssistantPanel(voice, actions, sources, service, accounts, look);
    }

    private readonly AssistantDialog settings = new(dialogs);
    private int registration;
    private bool open;
    private bool connected;
    private DesktopFeatures features;
    private Task speechReady = Task.CompletedTask;
    private bool speechOnly;

    internal void SetFeatures(DesktopFeatures features)
    {
        const DesktopFeature relevant = DesktopFeature.AskAl | DesktopFeature.Stt;
        if (((this.features.Disabled ^ features.Disabled) & relevant) != 0) settings.Withdraw();
        this.features = features;
        popup.Enabled = features.IsEnabled(DesktopFeature.AskAl);
        popup.Editor!.SetSpeech(features.IsEnabled(DesktopFeature.Stt));
        if (!popup.Enabled) popup.Dismiss(restoreFocus: false);
        Sync();
    }

    internal void Connect()
    {
        open = true;
        Sync();
    }

    internal void Disconnect()
    {
        open = false;
        settings.Withdraw();
        popup.Detach();
        Sync();
    }

    private void Sync()
    {
        var active = open && popup.Enabled;
        var standalone = open && !popup.Enabled && features.IsEnabled(DesktopFeature.Stt);
        if (standalone != speechOnly)
        {
            speechOnly = standalone;
            speechReady = service.SetSpeechOnlyAsync(this, standalone);
        }
        if (connected == active) return;
        connected = active;
        registration++;
        if (active)
        {
            service.Register(this, panes.Capture);
            popup.Editor!.Connect();
        }
        else
        {
            popup.Editor!.Disconnect();
            service.Release(this);
        }
    }

    internal async Task ConfigureAsync(bool voiceFirst, bool setupProjects = false)
    {
        var selected = features;
        var revision = settings.Revision;
        bool Current() => open && !life.Ending && revision == settings.Revision;
        if (!selected.IsEnabled(voiceFirst ? DesktopFeature.Stt : DesktopFeature.AskAl)) return;
        if (speechOnly)
        {
            await speechReady;
            if (Current() && !dialogs.IsOpen)
                await SpeechDeviceDialog.ShowAsync(dialogs, service, devices, Current, settings.ShowAsync);
            return;
        }

        var projects = await Task.Run(() => stores.Projects().Load());
        if (!Current() || dialogs.IsOpen || !connected) return;
        if (setupProjects && projects.Projects.Count == 0)
        {
            await newProject();
            if (!Current() || dialogs.IsOpen || !connected) return;
            projects = await Task.Run(() => stores.Projects().Load());
            if (!Current() || dialogs.IsOpen || !connected || projects.Projects.Count == 0) return;
        }
        await new AssistantSettings(dialogs, service, accounts, devices, projects, voiceFirst,
            selected.IsEnabled(DesktopFeature.Stt), Current).ShowAsync(settings);
    }

    private void Finished(string message, NoticeSeverity severity)
    {
        var owner = registration;
        var scope = service.Revision;
        notices.Post(message, severity, new NoticeAction("View", () =>
        {
            if (connected && owner == registration && scope == service.Revision && commands.Available)
                popup.Open(shortcut: false, listen: false);
            return Task.CompletedTask;
        }));
    }
}
