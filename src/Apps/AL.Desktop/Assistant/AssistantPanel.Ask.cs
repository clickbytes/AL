using AL.Memory;

namespace AL.Desktop;

internal sealed partial class AssistantPanel
{
    internal Func<AskProfile, string, IReadOnlyList<AskSource>, CancellationToken, Task<AskAnswer>> Answer { get; set; }
        = AskProvider.AskAsync;

    private Task AskAsync() => AskAsync(waitingOnly: false);

    private string? unread;

    internal void SyncLauncher()
    {
        if (!connected) return;
        if (IsEffectivelyVisible) unread = null;
        owner.UpdateAskLauncher(IsEffectivelyVisible ? null : unread ?? (request is not null ? "…" : null));
    }

    private void ReportAnswer(bool failed = false)
    {
        if (!connected) return;
        Cue(failed ? AssistantCue.Error : AssistantCue.Answer);
        if (!IsEffectivelyVisible)
        {
            unread = failed ? "!" : "✓";
            owner.AssistantFinished(failed ? "Ask AL could not finish" : "Ask AL · Answer ready",
                failed ? NoticeSeverity.Warning : NoticeSeverity.Success);
        }
    }

    private void ReportResult(string message)
    {
        status.Text = message;
        if (connected && !IsEffectivelyVisible)
        {
            unread = "!";
            owner.AssistantFinished("Ask AL · " + message, NoticeSeverity.Information);
        }
    }

    private async Task AskAsync(bool waitingOnly)
    {
        if (request is not null) { request.Cancel(); return; }
        if (recording is not null) return;
        var promptText = question.Text?.Trim();
        if (string.IsNullOrWhiteSpace(promptText)) { question.Focus(); return; }
        if (Selection.Length == 0) { await owner.ConfigureAssistantAsync(); return; }
        var providerQuestion = promptText;
        if (followUp.IsVisible && followUp.IsChecked == true && previousQuestion is { } prior)
        {
            providerQuestion = $"Previous question: {prior}\nFollow-up (answer in this question's language): {promptText}";
            if (providerQuestion.Length > AskEvidence.MaximumQuestion)
            {
                status.Text = "Shorten your follow-up or turn off Follow up to start a new question.";
                return;
            }
        }
        loading?.Cancel();
        using var operation = new CancellationTokenSource();
        var token = operation.Token;
        request = operation;
        ask.Content = "Cancel";
        mic.IsEnabled = notes.IsEnabled = false;
        ClearAnswer();
        UpdateSuggestion();
        status.Text = "Finding evidence…";
        try
        {
            var options = service.Options;
            var revision = service.Revision;
            var filter = Filter(balanced: true);
            ActivityPage results;
            using (thinking.Begin("Finding evidence…"))
                results = await service.Store.QueryAsync(filter, token);
            token.ThrowIfCancellationRequested();
            var live = service.Waiting.Where(x => filter.Projects.Contains(x.ProjectId) && service.StillWaiting(x)).ToArray();
            var packet = AssistantEvidence.Build(options, waitingOnly ? [] : results.Items, live);
            var total = results.Summary.Sum(s => s.Count);
            var rows = packet.Sources.Select(s => packet.References[s.Id]).ToArray();
            showingAnswer = true;
            summary.Text = $"{total:N0} recorded · {live.Length} waiting now · {rows.Length} selected";
            summary.Text += service.Coverage.Length > 0 ? "\n" + service.Coverage : "\nGaps possible while AL was closed";
            foreach (var source in packet.Sources)
            {
                var row = packet.References[source.Id];
                citations[(row.ProjectId, row.Key)] = source.Id;
            }
            ShowRows(rows);
            response.Text = waitingOnly
                ? string.Join("\n", packet.Sources.Select(s => $"{s.Project} · {packet.References[s.Id].Title} [{s.Id}]"))
                : AssistantEvidence.Overview(options, results, packet);
            answerScroll.MaxHeight = 110;
            answerScroll.IsVisible = !string.IsNullOrEmpty(response.Text);
            answerScroll.Offset = default;
            previousQuestion = promptText;
            SyncQuickView();
            handoff.IsVisible = rows.Length > 0;
            if (waitingOnly && rows.Length == 0)
            {
                ReportResult("No connected pane is reporting a wait right now.");
                question.Text = "";
                return;
            }
            if (rows.Length == 0) { ReportResult("No matching evidence. Check projects, time range and source access."); return; }
            if (options.Profile is not { } profile)
            {
                status.Text = "Showing local facts. Select an assistant profile in Settings for an AI answer.";
                if (question.Text?.Trim() == promptText) question.Text = "";
                ReportAnswer();
                return;
            }
            var disclosed = rows.Select(i => i.ProjectId).Distinct().ToArray();
            if (!service.Approved(disclosed) || rows.Any(row => row.Kind == "decision"))
            {
                if (!IsEffectivelyVisible || !owner.IsActive)
                {
                    ReportResult("Nothing sent. Ask again to review these sources.");
                    return;
                }
                status.Text = "Review sources · Nothing sent yet";
                var preview = $"{AskProvider.Label(profile)} · {rows.Length} selected · Nothing sent yet\nThe CLI may send this question and evidence to the cloud. " +
                    "Sharing is allowed for these projects until settings change or AL closes. Decisions always need review. " +
                    "Sharing a CLI login with another process can require signing in again.\n\n" + providerQuestion + "\n\n" +
                    string.Join("\n\n", packet.Sources.Select(s => $"[{s.Id}] {s.Project}\n{s.Text}"));
                if (!await owner.ReviewAssistantTextAsync("Review sources for Ask AL", preview, "Allow and ask"))
                {
                    status.Text = "Nothing sent.";
                    return;
                }
                token.ThrowIfCancellationRequested();
                service.Approve(disclosed);
            }
            if (!await service.StillAllowedAsync(revision, token))
            {
                if (!token.IsCancellationRequested) ReportResult("The selected sources changed. Nothing sent.");
                return;
            }
            if (live.Any(item => !service.StillWaiting(item)))
            {
                ReportResult("A waiting pane changed. Ask again for current information.");
                return;
            }
            status.Text = "Asking " + AskProvider.Label(profile) + "…";
            AskAnswer answer;
            using (thinking.Begin(status.Text))
                answer = await Answer(profile, providerQuestion, packet.Sources, token);
            token.ThrowIfCancellationRequested();
            response.Text = answer.Text;
            followUp.IsVisible = true;
            followUp.IsChecked = true;
            answerScroll.MaxHeight = 175;
            answerScroll.IsVisible = true;
            answerScroll.Offset = default;
            ShowRows(answer.Sources.Select(id => packet.References[id]));
            var count = answer.Sources.Length;
            status.Text = $"{AskProvider.Label(profile)} · {(count == 1 ? "1 source" : $"{count} sources")} · Open a source to verify";
            if (question.Text?.Trim() == promptText) question.Text = "";
            ReportAnswer();
        }
        catch (OperationCanceledException) { if (connected) status.Text = "Question cancelled."; }
        catch (AskFailure failure) { status.Text = failure.Message; ReportAnswer(failed: true); }
        catch (Exception e) when (AssistantOptions.Expected(e))
        {
            status.Text = "Could not read the selected evidence.";
            ReportAnswer(failed: true);
        }
        finally
        {
            request = null;
            SyncLauncher();
            SyncQuickView();
            if (connected && !showingAnswer && dirty) Reload();
            ask.Content = "Ask";
            mic.IsEnabled = notes.IsEnabled = true;
        }
    }
}
