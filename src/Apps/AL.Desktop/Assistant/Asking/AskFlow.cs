using AL.Memory;

namespace AL.Desktop;

internal enum AskState { Draft, Review, Sending, Answered, Failed }

/// <summary>What the person asked and the memory query that belongs to it.</summary>
internal sealed record AskInput(string Question, ActivityQuery Filter, bool FollowUp = false, bool WaitingOnly = false,
    bool IncludeDecisions = false, bool Global = false, AskSubmission Submission = AskSubmission.Default);

/// <summary>The local facts of one question, shown before anything is sent.</summary>
internal sealed record AskFacts(AssistantOptions Options, ActivityPage History, EvidencePacket Evidence, int Waiting,
    bool WaitingOnly, string Coverage);

/// <summary>What a question reads. The assistant service gives it, a check substitutes it.</summary>
internal interface IAskSources
{
    AssistantOptions Options { get; }
    int Revision { get; }
    string Coverage { get; }
    SharingConsent Consent { get; }
    ActivityItem[] Waiting { get; }
    bool StillWaiting(ActivityItem item);
    Task<ActivityPage> QueryAsync(ActivityQuery query, CancellationToken token);
    Task<bool> StillAllowedAsync(int revision, CancellationToken token);
}

/// <summary>What a question shows and what it asks the person.</summary>
internal interface IAskScreen
{
    /// <summary>A preview can be shown now.</summary>
    bool CanReview { get; }
    /// <summary>A question starts: the earlier answer goes and Cancel is offered.</summary>
    void Started();
    IDisposable Progress(string caption);
    void ShowFacts(AskFacts facts);
    void ShowStatus(string text);
    /// <summary>An outcome without an answer that the person should know of.</summary>
    void Report(string message);
    Task<bool> ReviewAsync(string preview);
    void ShowAnswer(AskAnswer answer, EvidencePacket evidence, string provider);
    /// <summary>Empties the draft. With <paramref name="sent"/> only while it still holds that question.</summary>
    void ClearDraft(string? sent = null);
    /// <summary>The answer or the failure is ready.</summary>
    void Reported(bool failed);
    void Cancelled();
    void Ended();
}

/// <summary>One question at a time, from the draft over the review to the answer. Nothing else calls a provider, and
/// this only with a permit of <see cref="SharingPolicy"/>.</summary>
internal sealed class AskFlow(IAskSources sources, IAskScreen screen, Func<AskProfile, string> name)
{
    private CancellationTokenSource? running;

    internal required Func<SharingPolicy.Permit, CancellationToken, Task<AskAnswer>> Provider { get; set; }
    internal AskState State { get; private set; }
    internal bool Busy => running is not null;
    /// <summary>The question whose facts or answer are shown. A follow-up takes it along.</summary>
    internal string? Previous { get; private set; }
    private bool previousGlobal;

    internal static bool Allows(AskState from, AskState to) => to switch
    {
        AskState.Draft => true,
        AskState.Review => from is AskState.Draft or AskState.Answered or AskState.Failed,
        AskState.Sending => from is AskState.Review,
        AskState.Answered or AskState.Failed => from is AskState.Review or AskState.Sending,
        _ => false
    };

    internal void Cancel() => running?.Cancel();

    /// <summary>The answer is gone, so there is nothing to follow up.</summary>
    internal void Reset()
    {
        Previous = null;
        if (!Busy) State = AskState.Draft;
    }

    internal async Task AskAsync(AskInput input)
    {
        if (Busy) return;
        var previous = input.FollowUp && previousGlobal == input.Global ? Previous : null;
        if (SharingPolicy.Compose(input.Question, previous) is not { } question)
        {
            screen.ShowStatus("Shorten your follow-up or turn off Follow up to start a new question.");
            return;
        }
        using var operation = new CancellationTokenSource();
        running = operation;
        try
        {
            screen.Started();
            Move(AskState.Review);
            await RunAsync(input, question, operation.Token);
        }
        catch (Exception e) when (e is OperationCanceledException or AskFailure || AssistantOptions.Expected(e))
        {
            // A provider can report a late failure after the user revoked the scope.
            if (operation.IsCancellationRequested || e is OperationCanceledException)
            {
                Move(AskState.Draft);
                screen.Cancelled();
            }
            else Fail(e is AskFailure ? e.Message : "Could not read the selected evidence.");
        }
        finally
        {
            running = null;
            if (State is AskState.Review or AskState.Sending) State = AskState.Draft;
            screen.Ended();
        }
    }

    private async Task RunAsync(AskInput input, string question, CancellationToken token)
    {
        var options = sources.Options;
        var revision = sources.Revision;
        previousGlobal = input.Global;
        if (input.Global)
        {
            var global = SharingPolicy.Global(options.Profile, question, screen.CanReview, input.Submission);
            if (global.Refusal is { } reason) screen.Report(reason);
            else await SendAsync(input, global.Permit!, global.Evidence, revision, token);
            return;
        }
        ActivityPage history;
        using (screen.Progress("Finding evidence…"))
            history = await sources.QueryAsync(input.Filter, token);
        token.ThrowIfCancellationRequested();
        var live = sources.Waiting.Where(item =>
            input.Filter.Projects.Contains(item.ProjectId) && sources.StillWaiting(item)).ToArray();
        var decision = SharingPolicy.Decide(new(options, input.Filter.Projects, question, history.Items, live,
            input.WaitingOnly, input.IncludeDecisions, screen.CanReview, input.Submission == AskSubmission.Review), sources.Consent);
        Previous = input.Question;
        screen.ShowFacts(new(options, history, decision.Evidence, live.Length, input.WaitingOnly, sources.Coverage));
        if (decision.Refusal is { } refusal)
        {
            screen.Report(refusal);
            if (input.WaitingOnly && decision.Evidence.Sources.Length == 0) screen.ClearDraft();
        }
        else if (decision.LocalOnly)
        {
            screen.ShowStatus("Showing local facts. Select an assistant profile in Settings for an AI answer.");
            screen.ClearDraft(input.Question);
            Move(AskState.Answered);
            screen.Reported(failed: false);
        }
        else await SendAsync(input, decision.Permit!, decision.Evidence, revision, token);
    }

    private async Task SendAsync(AskInput input, SharingPolicy.Permit permit, EvidencePacket evidence, int revision,
        CancellationToken token)
    {
        if (permit.NeedsPreview)
        {
            screen.ShowStatus(permit.IsGlobal ? "Review question · Nothing sent yet" : "Review sources · Nothing sent yet");
            var accepted = await screen.ReviewAsync(permit.Preview(name(permit.Provider)));
            token.ThrowIfCancellationRequested();
            if (!accepted)
            {
                screen.ShowStatus("Nothing sent.");
                return;
            }
        }
        var unchanged = permit.IsGlobal
            ? revision == sources.Revision && permit.Provider == sources.Options.Profile && screen.CanReview
            : await sources.StillAllowedAsync(revision, token);
        token.ThrowIfCancellationRequested();
        if (permit.Outdated(unchanged, sources.StillWaiting) is { } outdated)
        {
            screen.Report(outdated);
            return;
        }
        // An accepted preview grants nothing if its projects or live panes have since changed.
        if (permit.NeedsPreview) permit = permit.Allow(sources.Consent);
        var provider = name(permit.Provider);
        screen.ShowStatus("Asking " + provider + "…");
        Move(AskState.Sending);
        AskAnswer answer;
        using (screen.Progress("Asking " + provider + "…"))
            answer = await Provider(permit, token);
        token.ThrowIfCancellationRequested();
        Previous = input.Question;
        screen.ShowAnswer(answer, evidence, provider);
        screen.ClearDraft(input.Question);
        Move(AskState.Answered);
        screen.Reported(failed: false);
    }

    private void Fail(string message)
    {
        Move(AskState.Failed);
        screen.ShowStatus(message);
        screen.Reported(failed: true);
    }

    private void Move(AskState next) => State = Allows(State, next) ? next
        : throw new InvalidOperationException($"Ask AL cannot go from {State} to {next}.");
}
