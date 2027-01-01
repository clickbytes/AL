using AL.Memory;

namespace AL.Desktop;

internal enum AssistantPage { Ask, Activity, Attention, Memory }

/// <summary>What the activity pages read and write. The assistant service gives it.</summary>
internal interface IActivityMemory
{
    AssistantOptions Options { get; }
    int Revision { get; }
    string Coverage { get; }
    DateTimeOffset? LastCompleteImport { get; }
    ActivityItem[] Waiting { get; }
    bool StillWaiting(ActivityItem item);
    Task<ActivityPage> QueryAsync(ActivityQuery query, CancellationToken token);
    Task<IReadOnlyList<ActivityItem>> FailuresAsync(ActivityQuery query, CancellationToken token);
    Task<ActivityItem?> FindAsync(Guid project, string key);
    Task MarkReadAsync(Guid project, long through);
    Task AddDecisionAsync(ActivityItem item);
}

/// <summary>One page of activity and its lines. Null rows and summary keep what is shown.</summary>
internal sealed record ActivityListing(ActivityItem[]? Rows, string? Summary, string Status, bool More = false,
    bool MarkRead = false);

/// <summary>A decision that the person wrote, and the row it is based on.</summary>
internal sealed record DecisionDraft(MemoryProject Project, ActivityItem? Source, string Body);

internal enum DecisionResult { Saved, SourceUnavailable, Outdated }

/// <summary>The text of a handoff and the number of rows it names.</summary>
internal sealed record HandoffDraft(int Count, string Text);

/// <summary>The activity pages: their query, paging, unread marks and saved decisions.</summary>
internal sealed class ActivityList(IActivityMemory memory, Func<AskProfile, string> name)
{
    private CancellationTokenSource? loading;
    private ActivityQuery? query;
    private ActivityPage? result;

    /// <param name="range">The index of the time selector.</param>
    /// <param name="balanced">For a question: one head per project, and decisions only when asked.</param>
    internal static ActivityQuery Filter(AssistantPage page, Guid[] projects, int range, string search,
        bool balanced = false, bool includeDecisions = false)
    {
        var decisions = page == AssistantPage.Memory;
        var to = !decisions && range == 5 ? DateTimeOffset.MaxValue : DateTimeOffset.UtcNow;
        var from = decisions ? DateTimeOffset.MinValue : AssistantEvidence.Since(range, to);
        return new(projects, from, to, search, Unread: !decisions && range == 5, Decisions: decisions,
            Limit: balanced ? 250 : 50, Balanced: balanced, ExcludeDecisions: balanced && !includeDecisions);
    }

    internal void Cancel() => loading?.Cancel();

    internal void Forget()
    {
        query = null;
        result = null;
    }

    /// <summary>Reads the first page, or the next one below <paramref name="shown"/>. Null when another read or a
    /// change took over.</summary>
    internal async Task<ActivityListing?> LoadAsync(AssistantPage page, bool append, ActivityItem[] shown,
        Func<ActivityQuery> filter, Func<string, IDisposable?> progress)
    {
        loading?.Cancel();
        using var operation = new CancellationTokenSource();
        loading = operation;
        try
        {
            if (memory.Options.Projects.Length == 0)
                return new([], "Choose projects to see activity across your sessions.", memory.Coverage);
            if (!append) query = filter();
            if (query is null) return null;
            var next = append ? query with { Cursor = result?.Next } : query;
            using var reading = progress(append ? "Reading more activity…" : "Reading local activity…");
            var token = operation.Token;
            var data = await memory.QueryAsync(next, token);
            token.ThrowIfCancellationRequested();
            ActivityItem[] rows;
            string summary;
            var more = false;
            var markRead = false;
            if (page == AssistantPage.Attention)
            {
                var failures = await memory.FailuresAsync(next, token);
                token.ThrowIfCancellationRequested();
                var waiting = memory.Waiting.Where(row =>
                    next.Projects.Contains(row.ProjectId) && memory.StillWaiting(row)).ToArray();
                rows = [.. waiting, .. failures];
                summary = $"{waiting.Length} waiting · {failures.Count}{(failures.Count == 256 ? "+" : "")} " +
                    "failed in range";
            }
            else
            {
                rows = append ? [.. shown, .. data.Items] : [.. data.Items];
                more = data.Next is not null;
                markRead = next.Unread && data.Next is null && next.Search.Length == 0 && rows.Length > 0;
                var count = data.Summary.Sum(item => item.Count);
                summary = count == 0 ? "No recorded activity in this range." :
                    $"{count:N0} {(next.Decisions ? "decisions" : "events")} · {data.Summary.Count} projects";
            }
            result = data;
            return new(rows, summary, Status(page), more, markRead);
        }
        catch (OperationCanceledException) { return null; }
        catch (Exception e) when (AssistantOptions.Expected(e))
        {
            return operation.IsCancellationRequested ? null
                : new(null, null, "Activity unavailable. Check your settings or refresh.");
        }
        finally { if (loading == operation) loading = null; }
    }

    /// <summary>Acknowledges the unread changes up to the page that was read last, once the person agrees.</summary>
    /// <returns>Whether the list is to be read again.</returns>
    internal async Task<bool> MarkReadAsync(int shown, Func<string, Task<bool>> confirm, Func<IDisposable> progress)
    {
        if (query is not { Unread: true, Search.Length: 0 } filter || result is not { Next: null } view) return false;
        var revision = memory.Revision;
        if (!await confirm($"Acknowledge {shown} recorded changes in this view? Later arrivals will stay unread.") ||
            revision != memory.Revision || view != result) return false;
        using (progress())
            foreach (var id in filter.Projects)
            {
                if (revision != memory.Revision) return false;
                await memory.MarkReadAsync(id, view.Through);
            }
        return true;
    }

    internal async Task<DecisionResult> SaveDecisionAsync(DecisionDraft draft, int revision)
    {
        var (project, source, body) = draft;
        if (source is not null && (source.ProjectId != project.Id ||
            await memory.FindAsync(project.Id, source.Key) is null || revision != memory.Revision))
            return DecisionResult.SourceUnavailable;
        await memory.AddDecisionAsync(new($"decision/{Guid.NewGuid():N}", project.Id, DateTimeOffset.UtcNow,
            "decision", source?.Kind == "decision" ? "Updated decision" : "Decision", body.Trim(),
            Target: source?.Key ?? ""));
        return revision == memory.Revision ? DecisionResult.Saved : DecisionResult.Outdated;
    }

    /// <summary>Up to 32 of the rows that are shown, for the person to edit before it goes anywhere.</summary>
    internal static HandoffDraft Handoff(IReadOnlyList<ActivityItem> shown, string? goal, AssistantOptions options)
    {
        var lines = shown.Take(32).Select(item =>
        {
            var reference = item.Kind is "ci" or "git" ? " · " + item.Target : "";
            return $"{AssistantEvidence.When(item)} [{AssistantEvidence.Project(options, item.ProjectId)}] " +
                $"{item.Title} · {item.Detail}{reference}";
        }).ToArray();
        var draft = string.Join("\n", lines);
        return new(lines.Length,
            $"Goal: {goal ?? ""}\nReviewed evidence:\n{draft[..Math.Min(draft.Length, 12000)]}\nNext steps: ");
    }

    private string Status(AssistantPage page)
    {
        var profile = memory.Options.Profile;
        var status = memory.Coverage.Length > 0 ? memory.Coverage : page == AssistantPage.Ask
            ? (profile is null ? "Local only" : name(profile)) + " · Gaps possible while closed"
            : "Recorded sources only · Gaps possible while closed";
        if (page != AssistantPage.Ask && memory.LastCompleteImport is { } updated)
            status += $" · Last full import {updated:t}";
        return status;
    }
}
