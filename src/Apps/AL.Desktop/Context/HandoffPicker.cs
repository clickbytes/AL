using AL.Session.Contracts;

namespace AL.Desktop;

/// <summary>Choose a destination. A selection is bound to the exact session shown in the list.</summary>
internal sealed class HandoffPicker(IActivePane active, SessionController host, INavigator navigator,
    IScreenOpener opener, IToolPicker picker, IDialogs dialogs, INotices notices, WorkspaceToolHost pages,
    AgentAccounts accounts, AgentSignInStates signIns, TerminalInsertion insertion, HandoffDestinations destinations)
{
    internal Task SendToAsync(Handoff content)
    {
        if (content.Text.Length > 256 * 1024) { notices.Refuse("Select at most 256K characters."); return Task.CompletedTask; }
        var targetCurrent = active.Capture();
        bool current() => targetCurrent() && content.StillAllowed?.Invoke() != false;
        var options = new List<ToolChoice>();
        foreach (var target in host.Sessions.Where(x => !x.Exited))
        {
            var label = $"{WorkspaceStyle.ProfileLabel(target.Shell)} · PID {target.ProcessId}";
            var local = destinations.FindLocal(target.Id);
            var title = LocalTitle(local, destinations.Label, label);
            options.Add(new(title, $"Review before inserting · {content.Text.Length:N0} characters", () =>
            {
                if (current() && destinations.FindLocal(target.Id) == local) return SendExistingAsync(target, content);
                notices.Refuse(CommandAvailability.Outdated);
                return Task.CompletedTask;
            }));
        }
        options.Add(new("New terminal…", "Open a new screen and review input", async () =>
        {
            if (await opener.OpenShellAsync(null, null) is { } opened) await insertion.ReviewAsync(opened, content);
        }));
        options.Add(new("New agent here…", "Choose a local folder and an agent account", async () =>
        {
            if (accounts.CommandProfiles().Count == 0) { notices.Refuse("Add an agent account first."); return; }
            var folder = destinations.Folder();
            folder ??= await dialogs.PickFolderAsync("Choose a local folder for the agent");
            if (folder is null || !current() || await FileAgentDialog.ChooseAsync(dialogs, accounts, signIns, folder) is not { } account || !current()) return;
            LocalFiles.CheckFolder(folder);
            if (pages.Current == FileBrowser.Name) navigator.LeavePage();
            if (await destinations.StartAgent(new AgentLaunch(account, Folder: folder)) is { } opened)
                await insertion.ReviewAsync(opened, content);
        }));
        options.Add(new("Scratchpad", "Append to this session's notes", () => destinations.Append(content.Text)));
        return picker.ShowAsync("Send to…", options, current, "Filter terminals and destinations…");
    }

    internal static string LocalTitle((Guid Screen, Guid Pane)? local, Func<Guid, Guid, string> label, string terminal) =>
        local is { } target ? $"{label(target.Screen, target.Pane)} · {terminal}" : terminal;

    internal async Task SendExistingAsync(SessionInfo expected, Handoff content)
    {
        if (content.StillAllowed?.Invoke() == false || !host.Sessions.Any(s => s.Id == expected.Id && !s.Exited &&
            s.StartedUtcTicks == expected.StartedUtcTicks && s.Epoch == expected.Epoch))
        {
            notices.Refuse(CommandAvailability.Outdated);
            return;
        }
        if (pages.Current == FileBrowser.Name) navigator.LeavePage();
        if (active.Controller.Current?.Id != expected.Id || !active.Controller.CanWrite)
            await destinations.SelectLocal(expected.Id);
        await insertion.ReviewAsync(expected, content);
    }
}

internal sealed record HandoffDestinations(Func<Guid, Guid, string> Label, Func<string?> Folder,
    Func<AgentLaunch, Task<SessionInfo?>> StartAgent, Func<string, Task> Append,
    Func<Guid, (Guid Screen, Guid Pane)?> FindLocal, Func<Guid, Task> SelectLocal);
