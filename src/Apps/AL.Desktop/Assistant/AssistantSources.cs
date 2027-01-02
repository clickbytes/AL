using AL.Memory;

namespace AL.Desktop;

/// <summary>Reviews evidence in its original project scope. Navigation must recheck the revision after every await.</summary>
internal sealed class AssistantSources(AssistantService service, IDialogs dialogs, INotices notices, IWindowLife life,
    Func<Guid, Guid, Guid, int, Task> showAgent, Func<ActivityItem, int, Task> showPane,
    Func<string, int, Task> handoff)
{
    private readonly AssistantDialog review = new(dialogs);
    internal void WithdrawReview() => review.Withdraw();
    internal IDialogs Dialogs => dialogs;
    internal void DecisionSaved() => notices.Post("Decision saved locally.", NoticeSeverity.Success);
    internal Task AssistantHandoffAsync(string text, int revision) => handoff(text, revision);
    internal Task<bool> ReviewAssistantTextAsync(string title, string text, string? action) =>
        AssistantReview.ShowAsync(dialogs, title, text, action, review);

    internal async Task ShowAssistantItemAsync(ActivityItem item)
    {
        var scope = service.Revision;
        var revision = review.Revision;
        bool Stale() => life.Ending || revision != review.Revision || scope != service.Revision;
        var project = service.Options.Projects.FirstOrDefault(p => p.Id == item.ProjectId);
        if (project is null || !await service.StillAllowedAsync(scope, default) || Stale()) return;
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
            if (Stale()) return;
            detail += source is null ? "\n\nOriginal source removed or expired." :
                $"\n\n{(source.Kind == "decision" ? "Supersedes" : "Based on")} · {AssistantEvidence.When(source)} · {source.Title}\n{source.Detail}";
        }
        if (item.Kind is "git" or "ci") detail += $"\n{item.Target}";
        if (item.Kind == "git") detail += $"\n{item.Worktree}";
        if (!await ReviewAssistantTextAsync(item.Title, detail, action) ||
            !await service.StillAllowedAsync(scope, default) || Stale()) return;
        if (item.Kind == "decision")
        {
            if (await Dialogs.ConfirmAsync("Delete decision?", "Remove this note from local memory?", "Delete",
                ConfirmationKind.Neutral) && !Stale()) await service.DeleteAsync(item);
            return;
        }
        if (item.Kind == "agent" && item.SessionId is { } run && item.ProfileId is { } account)
        {
            await showAgent(item.ProjectId, run, account, scope);
            return;
        }
        if (item.Kind == "git")
        {
            if (project.Repository != item.Worktree || item.Target.Length is not (40 or 64) ||
                !item.Target.All(char.IsAsciiHexDigit)) { notices.Refuse("The repository has changed."); return; }
            var summary = await Task.Run(() => GitLens.RunAsync(item.Worktree, CancellationToken.None,
                "show", "--no-ext-diff", "--no-textconv", "--no-show-signature", "--format=%h %s", "--stat", item.Target));
            if (!Stale()) await ReviewAssistantTextAsync("Commit summary", summary, null);
            return;
        }
        if (item.SessionId is null || item.Generation is null) return;
        await showPane(item, scope);
    }
}
