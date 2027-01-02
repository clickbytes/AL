namespace AL.Desktop;

/// <summary>Shows one question of <see cref="AskFlow"/> in the views of the panel.</summary>
internal sealed class AskScreen(AskPrompt prompt, AskAnswerView answer, AssistantPagesView pages, AskVoiceStrip voice,
    BusyIndicator thinking, AskNotices notices, AskScreen.Host host) : IAskScreen
{
    /// <param name="Clear">Removes the earlier answer.</param>
    /// <param name="Sync">Shows what fits the state of the panel.</param>
    /// <param name="Ended">Reads the activity that arrived meanwhile.</param>
    internal sealed record Host(Func<bool> Connected, Func<bool> CanReview, Func<string, Task<bool>> Review,
        Action Clear, Action Sync, Action Ended);

    public bool CanReview => host.CanReview();

    public void Started()
    {
        pages.CancelLoad();
        prompt.Asking(true);
        voice.Microphone.IsEnabled = false;
        host.Clear();
        pages.UpdateSuggestion();
        answer.Status.Text = pages.Global ? "Review question · Nothing sent yet" : "Finding evidence…";
    }

    public IDisposable Progress(string caption) => thinking.Begin(caption);

    public void ShowFacts(AskFacts facts)
    {
        var packet = facts.Evidence;
        var rows = packet.Sources.Select(source => packet.References[source.Id]).ToArray();
        var total = facts.History.Summary.Sum(summary => summary.Count);
        pages.Summary.Text = $"{total:N0} recorded · {facts.Waiting} waiting now · {rows.Length} selected" +
            (facts.Coverage.Length > 0 ? "\n" + facts.Coverage : "\nGaps possible while AL was closed");
        answer.ShowFacts(facts);
        pages.ShowRows(rows);
        pages.OfferHandoff(rows.Length > 0);
    }

    public void ShowStatus(string text) => answer.Status.Text = text;

    public void Report(string message)
    {
        answer.Status.Text = message;
        notices.Outcome(message);
    }

    public Task<bool> ReviewAsync(string preview) => host.Review(preview);

    public void ShowAnswer(AskAnswer reply, EvidencePacket evidence, string provider)
    {
        prompt.OfferFollowUp(true);
        answer.ShowAnswer(reply.Text);
        pages.ShowRows(reply.Sources.Select(id => evidence.References[id]));
        var count = reply.Sources.Length;
        if (count == 0)
        {
            answer.Status.Text = $"{provider} · Global · No project data shared";
            return;
        }
        var sources = count == 1 ? "1 source" : $"{count} sources";
        answer.Status.Text = $"{provider} · {sources} · Open a source to verify";
    }

    public void ClearDraft(string? sent = null) => prompt.Clear(sent);

    public void Reported(bool failed) => notices.Answer(failed);

    public void Cancelled()
    {
        if (host.Connected()) answer.Status.Text = "Question cancelled.";
    }

    public void Ended()
    {
        notices.Sync();
        host.Sync();
        host.Ended();
        prompt.Asking(false);
        voice.Microphone.IsEnabled = true;
    }
}
