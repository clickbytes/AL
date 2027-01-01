using AL.Desktop;
using AL.Memory;
using static AskMemory;

/// <summary>The activity pages against a substitute memory.</summary>
internal static class ActivityListChecks
{
    internal static async Task RunAsync()
    {
        CheckFilter();
        await CheckPagesAsync();
        await CheckMarkReadAsync();
        await CheckDecisionsAsync();
        CheckHandoff();
        Console.WriteLine("PASS Ask AL activity: filters, pages, unread marks, saved decisions and handoff text");
    }

    private static void CheckFilter()
    {
        var unread = ActivityList.Filter(AssistantPage.Activity, [Alpha], 5, "text");
        Check(unread is { Unread: true, Search: "text", Limit: 50, Balanced: false } &&
            unread.To == DateTimeOffset.MaxValue, "since review");
        var decisions = ActivityList.Filter(AssistantPage.Memory, [Alpha], 5, "");
        Check(decisions is { Decisions: true, Unread: false } && decisions.From == DateTimeOffset.MinValue,
            "decisions of every time");
        var question = ActivityList.Filter(AssistantPage.Ask, [Alpha], 0, "", balanced: true);
        Check(question is { Balanced: true, ExcludeDecisions: true, Limit: 250 }, "a question leaves decisions out");
        Check(!ActivityList.Filter(AssistantPage.Ask, [Alpha], 0, "", true, includeDecisions: true).ExcludeDecisions,
            "unless included");
    }

    private static async Task CheckPagesAsync()
    {
        var memory = new AskMemory { LastCompleteImport = DateTimeOffset.Now };
        var list = new ActivityList(memory, _ => "Account");
        var listing = await LoadAsync(list, AssistantPage.Activity);
        Check(listing is { Rows.Length: 2, Summary: "2 events · 2 projects", More: false, MarkRead: false } &&
            listing.Status.StartsWith("Recorded sources only") && listing.Status.Contains("Last full import"),
            "activity page");
        Check((await LoadAsync(list, AssistantPage.Ask))!.Status == "Account · Gaps possible while closed",
            "the Ask page names the provider");
        memory.Failures.Add(Row(Alpha, "failed", "ci"));
        memory.Waiting = [Wait(Alpha, "pane"), Wait(Elsewhere, "other")];
        listing = await LoadAsync(list, AssistantPage.Attention);
        Check(listing is { Rows.Length: 2, Summary: "1 waiting · 1 failed in range" }, "attention page");
        memory.Options = AssistantOptions.Empty;
        listing = await LoadAsync(list, AssistantPage.Activity);
        Check(listing is { Rows.Length: 0 } && listing.Summary!.StartsWith("Choose projects"), "no projects");
    }

    private static async Task CheckMarkReadAsync()
    {
        var memory = new AskMemory();
        var list = new ActivityList(memory, _ => "Account");
        await LoadAsync(list, AssistantPage.Activity);
        var asked = 0;
        Task<bool> Confirm(string _) { asked++; return Task.FromResult(true); }
        Check(!await list.MarkReadAsync(2, Confirm, () => new MemoryStream()) && asked == 0,
            "only unread views are marked");
        var listing = await LoadAsync(list, AssistantPage.Activity, range: 5);
        Check(listing is { MarkRead: true }, "a whole unread view");
        Check(!await list.MarkReadAsync(2, _ => Task.FromResult(false), () => new MemoryStream()) &&
            memory.Read.Count == 0, "declined");
        Check(!await list.MarkReadAsync(2, _ => { memory.Revision++; return Task.FromResult(true); },
            () => new MemoryStream()) && memory.Read.Count == 0, "changed during the question");
        Check(await list.MarkReadAsync(2, Confirm, () => new MemoryStream()) &&
            memory.Read.SequenceEqual([(Alpha, 7L), (Beta, 7L)]), "marked up to the page that was read");
        list.Forget();
        Check(!await list.MarkReadAsync(2, Confirm, () => new MemoryStream()), "a forgotten view");
    }

    private static async Task CheckDecisionsAsync()
    {
        var memory = new AskMemory();
        var list = new ActivityList(memory, _ => "Account");
        var project = memory.Options.Projects[0];
        var source = memory.Rows[0];
        Check(await list.SaveDecisionAsync(new(project, source, "  Keep it  "), 0) == DecisionResult.Saved &&
            memory.Added[^1] is { Kind: "decision", Title: "Decision", Detail: "Keep it" } saved &&
            saved.Target == source.Key && saved.ProjectId == Alpha, "saved with its source");
        memory.Rows.Add(Row(Alpha, "old", "decision"));
        await list.SaveDecisionAsync(new(project, memory.Rows[^1], "New"), 0);
        Check(memory.Added[^1].Title == "Updated decision", "supersedes");
        Check(await list.SaveDecisionAsync(new(project, Row(Beta, "two"), "Text"), 0) ==
            DecisionResult.SourceUnavailable, "a source of another project");
        Check(await list.SaveDecisionAsync(new(project, Row(Alpha, "deleted"), "Text"), 0) ==
            DecisionResult.SourceUnavailable && memory.Added.Count == 2, "a deleted source");
        Check(await list.SaveDecisionAsync(new(project, null, "Text"), 5) == DecisionResult.Outdated,
            "settings changed meanwhile");
    }

    private static void CheckHandoff()
    {
        var rows = Enumerable.Range(0, 40).Select(i => Row(Alpha, "row" + i, i == 0 ? "git" : "agent") with
        {
            Target = "commit-id"
        }).ToArray();
        var draft = ActivityList.Handoff(rows, "Ship it", Selected(null));
        Check(draft.Count == 32 && draft.Text.StartsWith("Goal: Ship it\nReviewed evidence:\n") &&
            draft.Text.EndsWith("\nNext steps: ") && draft.Text.Split("commit-id").Length == 2, "handoff text");
    }

    private static Task<ActivityListing?> LoadAsync(ActivityList list, AssistantPage page, int range = 0) =>
        list.LoadAsync(page, append: false, [], () => ActivityList.Filter(page, [Alpha, Beta], range, ""),
            _ => null);

    private static void Check(bool success, string stage)
    {
        if (!success) throw new InvalidOperationException("Ask AL activity: " + stage);
    }
}
