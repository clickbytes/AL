using AL.Memory;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private AssistantPanel? assistant;

    private Control BuildAssistantPage()
    {
        assistant = new AssistantPanel(this, Services.Assistant, Services.Accounts, Text, Muted, Accent, ThemeBorder,
            ThemeAlert);
        Opened += (_, _) =>
        {
            Services.Assistant.Register(this, CaptureAssistantPanes);
            assistant.Connect();
        };
        Closed += (_, _) =>
        {
            assistant.Disconnect();
            Services.Assistant.Release(this);
        };
        return assistant;
    }

    internal Task<string?> PickAssistantFolderAsync(string label) => CliDialogs.PickFolderAsync(label);

    internal Task ConfigureAssistantAsync() => ShowAssistantSettingsAsync(voiceFirst: false);

    private async Task ShowAssistantSettingsAsync(bool voiceFirst)
    {
        var projects = await Task.Run(() => WorkspaceStorage.Projects().Load());
        if (closing || AlDialogHost.For(this).IsOpen) return;
        await new AssistantSettings(this, Services.Assistant, Services.Accounts, projects, voiceFirst).ShowAsync();
    }

    private IEnumerable<PaneObservation> CaptureAssistantPanes()
    {
        if (closing || Phases.IsRestoringLayout) yield break;
        foreach (var (screen, layout) in layouts)
        foreach (var leaf in layout.Panes)
        {
            var owner = panes.GetValueOrDefault(leaf.PaneId)?.Controller;
            var session = owner?.Current ?? controller.Sessions.FirstOrDefault(x => x.Id == leaf.SessionId);
            if (session is null || session.Exited || !(owner ?? controller).Connected) continue;
            yield return new(Workspace.Id, screen, leaf.PaneId, (owner ?? controller).Generation, session,
                Services.SessionProfiles.Find(session.Id), Services.AgentStates.Find(session.Id));
        }
    }

    internal async Task ShowAssistantItemAsync(ActivityItem item)
    {
        var service = Services.Assistant;
        var scope = service.Revision;
        var project = service.Options.Projects.FirstOrDefault(p => p.Id == item.ProjectId);
        if (project is null || !await service.StillAllowedAsync(scope, default) || closing) return;
        var action = item.Kind switch
        {
            "decision" => "Delete decision…",
            "agent" => "Agent history",
            "git" => "Read commit",
            "status" or "terminal" => "Show live pane",
            _ => null
        };
        var detail = $"{project.Name} · {item.Occurred.LocalDateTime:g}\n{item.Detail}";
        if (item.Kind == "decision" && item.Target.Length > 0)
        {
            var source = await service.Store.FindAsync(item.ProjectId, item.Target, default);
            if (scope != service.Revision || closing) return;
            detail += source is null ? "\n\nOriginal source removed or expired." :
                $"\n\n{(source.Kind == "decision" ? "Supersedes" : "Based on")} · {AssistantEvidence.When(source)} · {source.Title}\n{source.Detail}";
        }
        if (item.Kind is "git" or "ci") detail += $"\n{item.Target}";
        if (item.Kind == "git") detail += $"\n{item.Worktree}";
        if (!await ReviewAssistantTextAsync(item.Title, detail, action) ||
            !await service.StillAllowedAsync(scope, default) || closing) return;
        if (item.Kind == "decision")
        {
            if (await ConfirmAsync("Delete decision?", "Remove this note from local memory?", "Delete",
                ConfirmationKind.Neutral) && scope == service.Revision) await service.DeleteAsync(item);
            return;
        }
        if (item.Kind == "agent" && item.SessionId is { } run && item.ProfileId is { } account)
        {
            if (QuickAskVisible) DismissQuickAsk(restoreFocus: false);
            await OpenAgentHistoryAsync(item.ProjectId);
            if (!closing && scope == service.Revision && tools.Current == AgentHistoryPage &&
                !agentHistory.FocusRecord(run, account)) Refuse("The original run is no longer listed in this project.");
            return;
        }
        if (item.Kind == "git")
        {
            if (project.Repository != item.Worktree || item.Target.Length is not (40 or 64) ||
                !item.Target.All(char.IsAsciiHexDigit)) { Refuse("The repository has changed."); return; }
            var summary = await Task.Run(() => GitLens.RunAsync(item.Worktree, CancellationToken.None,
                "show", "--no-ext-diff", "--no-textconv", "--no-show-signature", "--format=%h %s", "--stat", item.Target));
            if (!closing && scope == service.Revision) await ReviewAssistantTextAsync("Commit summary", summary, null);
            return;
        }
        if (item.SessionId is null || item.Generation is null) return;
        var membership = await Task.Run(() => WorkspaceStorage.Projects().Load().Membership);
        if (scope != service.Revision || closing) return;
        foreach (var window in OpenSessionWindows())
        foreach (var pane in window.CaptureAssistantPanes())
        {
            if (!AssistantEvidence.Matches(item, pane, membership) || window.tabs.FindView(pane.Screen) is null) continue;
            if (QuickAskVisible) DismissQuickAsk(restoreFocus: false);
            window.BringForward();
            await window.SelectOverviewNodeAsync(new(window, pane.Screen, pane.Pane, "", "", false, 0));
            return;
        }
        Refuse("The original pane is no longer available. No session was started.");
    }

    internal Task<bool> ReviewAssistantTextAsync(string title, string text, string? action)
    {
        var dialog = new Window { Title = title, Width = 580, Height = 410 };
        var dismiss = ActionButton(action is null ? "Close" : "Cancel");
        dismiss.IsCancel = true;
        dismiss.Click += (_, _) => CloseAlDialog(dialog);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 10, 0, 0), Children = { dismiss } };
        if (action is not null)
        {
            var accept = ActionButton(action, WorkspaceButtonVariant.Primary);
            accept.Name = "AssistantReviewAccept";
            accept.Click += (_, _) => CloseAlDialog(dialog, true);
            buttons.Children.Add(accept);
        }
        DockPanel.SetDock(buttons, Dock.Bottom);
        var body = new TextBox { IsReadOnly = true, TextWrapping = TextWrapping.Wrap, AcceptsReturn = true, Text = text };
        ScrollViewer.SetVerticalScrollBarVisibility(body, Avalonia.Controls.Primitives.ScrollBarVisibility.Auto);
        dialog.Content = new DockPanel { Margin = new Thickness(14), Children = { buttons, body } };
        return ShowAlDialogAsync<bool>(dialog, () => dismiss.Focus());
    }

    internal Task AssistantHandoffAsync(string text, int revision) =>
        SendToAsync(new Handoff(text, StillAllowed: () => Services.Assistant.Revision == revision));
}
