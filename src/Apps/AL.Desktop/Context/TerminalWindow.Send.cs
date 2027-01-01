using AL.Session.Contracts;

namespace AL.Desktop;

internal sealed record Handoff(string Text, string[]? Paths = null, Func<bool>? StillAllowed = null)
{
    internal static Handoff Files(string[] paths) => new(string.Join(Environment.NewLine, paths), paths);

    // Embedded Enter, Tab or escape sequences must not act as keys even in a shell without bracketed paste.
    internal string Inline() => string.Concat(Text.ReplaceLineEndings(" ").Select(c => char.IsControl(c) ? ' ' : c));
}

internal sealed partial class TerminalWindow
{
    private Task SendToAsync(Handoff content)
    {
        if (content.Text.Length > 256 * 1024) { Refuse("Select at most 256K characters."); return Task.CompletedTask; }
        var targetCurrent = CaptureLocationTarget();
        bool current() => targetCurrent() && content.StillAllowed?.Invoke() != false;
        var options = new List<ToolChoice>();
        foreach (var target in controller.Sessions.Where(x => !x.Exited))
        {
            var label = $"{ShellName(target.Shell)} · PID {target.ProcessId}";
            var title = label;
            foreach (var (screen, layout) in layouts)
            {
                if (layout.Panes.FirstOrDefault(x => x.SessionId == target.Id) is not { } leaf) continue;
                title = $"{PalettePaneLabel(screen, leaf.PaneId)} · {label}";
                break;
            }
            options.Add(new(title, $"Review before inserting · {content.Text.Length:N0} characters",
                () => SendExistingAsync(target, content)));
        }
        options.Add(new("New terminal…", "Open a new screen and review input", async () =>
        {
            if (await NewScreenAsync(null, null) is { } opened) await ReviewInsertAsync(opened, content);
        }));
        options.Add(new("New agent here…", "Choose a local folder and an agent account", async () =>
        {
            if (Services.Accounts.CommandProfiles().Count == 0) { Refuse("Add an agent account first."); return; }
            var folder = ShowingFiles ? files.Context.Here : null;
            folder ??= await Dialogs.PickFolderAsync("Choose a local folder for the agent");
            if (folder is null || !current() || await FileAgentDialog.ChooseAsync(Dialogs, Services.Accounts, Services.SignIns, folder) is not { } account || !current()) return;
            LocalFiles.CheckFolder(folder);
            if (ShowingFiles) tools.ReturnToTerminal();
            if (await StartAgentAsync(new AgentLaunch(account, Folder: folder)) is { } opened)
                await ReviewInsertAsync(opened, content);
        }));
        options.Add(new("Scratchpad", "Append to this session's notes", () => ShowScratchpadAsync(content.Text)));
        return ToolPicker.ShowAsync(Dialogs, Notices, "Send to…", options, current, "Filter terminals and destinations…");
    }

    private async Task SendExistingAsync(SessionInfo expected, Handoff content)
    {
        if (!controller.Sessions.Any(s => s.Id == expected.Id && !s.Exited &&
            s.StartedUtcTicks == expected.StartedUtcTicks && s.Epoch == expected.Epoch))
        {
            Refuse(CommandAvailability.Outdated);
            return;
        }
        if (ShowingFiles) tools.ReturnToTerminal();
        if (ActiveController.Current?.Id != expected.Id) await JumpToTerminalAsync(expected.Id);
        await ReviewInsertAsync(expected, content);
    }

    private async Task JumpToTerminalAsync(Guid id)
    {
        foreach (var (screen, layout) in layouts)
        {
            if (layout.Panes.FirstOrDefault(x => x.SessionId == id) is not { } pane) continue;
            if (displayedTab != screen) await SelectViewAsync(screen);
            if (displayedTab == screen && ActiveLayout?.Panes.Any(x => x.PaneId == pane.PaneId && x.SessionId == id) == true)
                FocusPane(pane.PaneId);
            return;
        }
        await SelectAsync(id);
    }

    private async Task ReviewInsertAsync(SessionInfo expected, Handoff content)
    {
        var owner = ActiveController;
        var view = ActiveTerminal;
        var activation = owner.Activation;
        var generation = owner.Generation;
        using (statusBar.Activity.Begin($"Waiting for input · PID {expected.ProcessId}…"))
        for (var attempt = 0; attempt < 50 && owner.Frame is null; attempt++)
        {
            if (closing || owner.Current?.Id != expected.Id || !owner.Connected) break;
            await Task.Delay(50);
            if (owner.Activation != activation || owner.Generation != generation || owner != ActiveController || view != ActiveTerminal)
            {
                Refuse(CommandAvailability.Outdated);
                return;
            }
        }
        if (owner.Current is not { Exited: false } shown || shown.Id != expected.Id ||
            shown.StartedUtcTicks != expected.StartedUtcTicks || owner.ActiveWriter is not { } target ||
            !view.CanWrite || view.Pasting || tools.IsVisible)
        {
            Refuse("The selected terminal is unavailable or read-only. Nothing was inserted.");
            return;
        }
        var capture = CaptureCommandTarget(ActiveViewId);
        bool Valid() => content.StillAllowed?.Invoke() != false && !BlocksTerminalInput && ActiveTerminal == view && ActiveController == owner &&
            CommandBlocker(capture) is null && target == owner.ActiveWriter;
        var text = content.Paths is null ? content.Inline() : content.Text;
        if (string.IsNullOrWhiteSpace(text)) return;
        var description = content.Paths is null ? "Line breaks and control keys become spaces." : "Use the shell's path quoting.";
        var preview = text.Length <= 600 ? text : text[..600] + $"\n… {text.Length:N0} characters total";
        var title = $"Insert into {ShellName(shown.Shell)} · PID {shown.ProcessId}?";
        if (content.StillAllowed is not null)
        {
            if (!Valid() || !await ReviewAssistantTextAsync(title,
                $"{description} AL will not press Enter.\n\n{text}", "Insert")) return;
        }
        else if (!await Dialogs.ConfirmAsync(title, $"{description} AL will not press Enter.\n\n{preview}",
            "Insert", ConfirmationKind.Neutral)) return;
        if (!Valid()) { Refuse(CommandAvailability.Outdated); return; }
        if (content.Paths is { } paths) await view.InsertPathsAsync(paths);
        else await TerminalPaste.RunAsync(view, owner, target, Valid, () => Task.FromResult<string?>(text),
            message => Notify(message, NoticeSeverity.Failure));
    }
}
