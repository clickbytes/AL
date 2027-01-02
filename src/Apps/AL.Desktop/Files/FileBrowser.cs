namespace AL.Desktop;

/// <summary>One Files overlay and the terminal whose writer was captured when it opened.</summary>
internal sealed class FileBrowser(WorkspaceToolHost pages, IPanes panes, IActivePane active, IWindowLife life,
    INavigator navigator, InputScopes input, INotices notices, Func<CommandTarget> capture,
    Func<CommandTarget, bool> current, Func<FilePanel?> dock, Func<Func<bool>> captureAccess)
{
    internal bool Enabled
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            if (value) return;
            requestedLocation = null;
            filesTarget = null;
            View?.Suspend();
            View?.Copies.Cancel();
        }
    } = true;

    // A handoff may deliberately switch panes. It still belongs to the source workspace and project.
    internal Func<bool> CaptureAccess() => captureAccess();

    internal Func<bool> Capture()
    {
        var access = CaptureAccess();
        var target = active.Capture();
        return () => access() && Enabled && !life.Ending && target();
    }

    internal const string Name = "Files";
    internal bool Showing => !life.Ending && pages.Current == Name;
    internal FilesView View { get; private set; } = null!;
    private CommandTarget? filesTarget;
    private (string Folder, string? Select)? requestedLocation;

    internal void Attach(FilesView view)
    {
        View = view;
        pages.GotFocus += (_, e) =>
        {
            if (Showing && e.Source == pages) view.FocusPanel();
        };
    }

    internal void Reveal(string path, string? select = null)
    {
        if (!Enabled) return;
        requestedLocation = (path, select);
        pages.Open(Name);
    }

    internal void OpenPaneFolder(Guid? pane, string path)
    {
        if (!Enabled || pane is not { } id || !input.TerminalHasKeys) return;
        navigator.ActivatePane(id);
        if (panes.ActiveLayout?.ActivePaneId != id) return;
        Reveal(path);
    }

    internal Task EnterFilesAsync()
    {
        if (!Enabled) return Task.CompletedTask;
        if (requestedLocation is null && !View.Busy && dock() is { } source)
            View.AdoptPanel(source);
        filesTarget = capture();
        var request = requestedLocation;
        requestedLocation = null;
        return View.EnterAsync(panes.ActivePane?.Footer.LastFolder, request?.Folder, request?.Select);
    }

    internal async Task InsertFilePathsAsync(IReadOnlyList<string> paths)
    {
        if (!Enabled || !Showing || filesTarget is not { } target || !current(target) ||
            !pages.CanReturnToTerminal() || target.Writer is null)
        {
            notices.Post("Return to a writable terminal and reopen Files to insert paths.", NoticeSeverity.Warning);
            return;
        }
        var view = active.Terminal;
        var owner = active.Controller;
        pages.ReturnToTerminal();
        if (active.Terminal != view || active.Controller != owner || owner.ActiveWriter != target.Writer)
        {
            notices.Post("The active terminal changed. No paths were inserted.", NoticeSeverity.Warning);
            return;
        }
        await view.InsertPathsAsync(paths);
    }
}
