using AL.Desktop;
using AL.Memory;
using static AskMemory;

/// <summary>The steps of one question with a substitute memory, panel and provider.</summary>
internal static class AskFlowChecks
{
    internal static async Task RunAsync()
    {
        CheckSteps();
        await CheckGlobalAsync();
        await CheckSubmissionAsync();
        await CheckReviewAsync();
        await CheckChangesDuringReviewAsync();
        await CheckFollowUpAsync();
        await CheckOutcomesAsync();
        await CheckCancelAsync();
        Console.WriteLine("PASS Ask AL flow: preview before the provider, changes during the preview, follow-up, " +
            "local facts, failure and cancel");
    }

    private static async Task CheckGlobalAsync()
    {
        var test = new Harness();
        test.Memory.Waiting = [Wait(Alpha, "private")];
        test.Memory.Consent.Grant([Alpha]);
        test.Screen.Accept = false;
        await test.AskAsync("Question only", global: true);
        Check(test.Screen.Previews.Single().Contains("Question only") && !test.Screen.Previews[0].Contains("private") &&
            test.Memory.Queries.Count == 0 && test.Sent.Count == 0 && test.Screen.Draft == "Question only",
            "Global decline never reads project memory or sends a transcript");
        test.Screen.Accept = true;
        await test.AskAsync("First", global: true);
        await test.AskAsync("Second", followUp: true, global: true);
        Check(test.Screen.Previews.Count == 3 && test.Sent.Count == 2 && test.Sent[1].Question.Contains("First") &&
            test.Sent.All(p => p.IsGlobal && p.Sources.IsEmpty && p.Projects.IsEmpty && !p.NeedsPreview) &&
            test.Memory.Queries.Count == 0 && !test.Memory.Consent.Covers([Beta]), "each Global turn needs approval");
        await test.AskAsync("Project", followUp: true);
        Check(test.Sent[^1].Question == "Project" && !test.Sent[^1].IsGlobal, "Global follow-up stays out of projects");
        await test.AskAsync("General", followUp: true, global: true);
        Check(test.Sent[^1].Question == "General", "project question stays out of Global");
        test.Screen.DuringReview = () => test.Memory.Revision++;
        await test.AskAsync("Outdated", global: true);
        test.Screen.CanReview = false;
        await test.AskAsync("Hidden", global: true);
        test.Screen.CanReview = true;
        test.Memory.Options = AssistantOptions.Empty;
        await test.AskAsync("No account", global: true);
        Check(test.Sent.Count == 4 && test.Screen.Draft == "No account", "stale, hidden and local-only questions stay local");
        var voice = new AssistantVoiceOptions();
        Check(GlobalSettingsCommands.Parse("Ustaw głośność na 37%.", voice)?.Options.Volume == 37 &&
            GlobalSettingsCommands.Parse("Wyłącz dźwięki.", voice)?.Options.Sounds == false &&
            GlobalSettingsCommands.Parse("/stt GPU", voice)?.Options.Device == VoiceDevice.GPU &&
            GlobalSettingsCommands.Parse("/volume 101", voice) is null &&
            GlobalSettingsCommands.Parse("/sounds off and enable sharing", voice) is null, "bounded local preferences");
    }

    private static async Task CheckSubmissionAsync()
    {
        var test = new Harness();
        await test.AskAsync("Only me", global: true, submission: AskSubmission.Send);
        Check(test.Screen.Previews.Count == 0 && test.Sent.Single().Sources.IsEmpty &&
            test.Memory.Queries.Count == 0 && !test.Memory.Consent.Covers([Alpha]), "direct Global send is one-shot");
        test.Screen.Accept = false;
        await test.AskAsync("Review", global: true, submission: AskSubmission.Review);
        await test.AskAsync("Automatic", global: true);
        Check(test.Screen.Previews.Count == 2 && test.Sent.Count == 1, "Enter and automatic Global still wait");
        test.Screen.CanReview = false;
        await test.AskAsync("Hidden", global: true, submission: AskSubmission.Send);
        Check(test.Sent.Count == 1, "hidden requests cannot use direct send");
        test.Screen.CanReview = true;
        await test.AskAsync("New projects", submission: AskSubmission.Send);
        Check(test.Screen.Previews.Count == 3 && test.Sent.Count == 1, "first project sharing still needs approval");
        test.Memory.Consent.Grant([Alpha, Beta]);
        await test.AskAsync("Review approved", submission: AskSubmission.Review);
        Check(test.Screen.Previews.Count == 4 && test.Sent.Count == 1, "Enter reviews authorized projects too");
        await test.AskAsync("Approved", submission: AskSubmission.Send);
        Check(test.Sent.Count == 2 && test.Sent[^1].Sources.Length == 2, "send with approved project sources");
    }

    private static void CheckSteps()
    {
        Check(AskFlow.Allows(AskState.Draft, AskState.Review) && AskFlow.Allows(AskState.Review, AskState.Sending) &&
            AskFlow.Allows(AskState.Sending, AskState.Answered) && AskFlow.Allows(AskState.Sending, AskState.Failed) &&
            AskFlow.Allows(AskState.Answered, AskState.Review) && AskFlow.Allows(AskState.Failed, AskState.Draft),
            "allowed steps");
        Check(!AskFlow.Allows(AskState.Draft, AskState.Sending) &&
            !AskFlow.Allows(AskState.Answered, AskState.Sending) &&
            !AskFlow.Allows(AskState.Failed, AskState.Sending) && !AskFlow.Allows(AskState.Draft, AskState.Answered) &&
            !AskFlow.Allows(AskState.Sending, AskState.Review), "nothing is sent without a review");
    }

    private static async Task CheckReviewAsync()
    {
        var test = new Harness();
        test.Screen.Accept = false;
        await test.AskAsync("First");
        Check(test.Screen.Previews.Count == 1 && test.Sent.Count == 0 && test.Flow.State == AskState.Draft &&
            test.Screen.Status == "Nothing sent." && !test.Memory.Consent.Covers([Alpha]), "declined preview");
        test.Screen.Accept = true;
        await test.AskAsync("First");
        var sent = test.Sent.Single();
        Check(!sent.NeedsPreview && sent.Sources.Length == 2 && sent.Question == "First" &&
            sent.Sources.All(source => test.Screen.Previews[^1].Contains(source.Text)), "sent what was shown");
        Check(test.Flow.State == AskState.Answered && test.Screen.Answers == 1 && !test.Flow.Busy, "answered");
        await test.AskAsync("Second");
        Check(test.Screen.Previews.Count == 2 && test.Sent.Count == 2, "allowed projects need no second preview");
        test.Memory.Consent.Expire();
        await test.AskAsync("Third");
        Check(test.Screen.Previews.Count == 3, "expired approval shows the preview again");
        test.Memory.Consent.Expire();
        test.Screen.CanReview = false;
        await test.AskAsync("Fourth");
        Check(test.Sent.Count == 3 && test.Screen.Reports[^1] == "Nothing sent. Ask again to review these sources.",
            "a hidden panel sends nothing new");
    }

    private static async Task CheckChangesDuringReviewAsync()
    {
        var test = new Harness();
        test.Screen.DuringReview = () => test.Memory.Revision++;
        await test.AskAsync("Changed settings");
        Check(test.Sent.Count == 0 && !test.Memory.Consent.Covers([Alpha]) &&
            test.Screen.Reports[^1] == "The selected sources changed. Nothing sent.",
            "settings or sources changed after the preview");
        test = new Harness();
        var wait = Wait(Alpha, "pane");
        test.Memory.Waiting = [wait];
        test.Screen.DuringReview = () => test.Memory.Gone.Add(wait);
        await test.AskAsync("Waiting");
        Check(test.Sent.Count == 0 && test.Flow.State == AskState.Draft && !test.Memory.Consent.Covers([Alpha]) &&
            test.Screen.Reports[^1] == "A waiting pane changed. Ask again for current information.",
            "a wait ended after the preview");
        test = new Harness();
        test.Screen.DuringReview = () => test.Flow.Cancel();
        await test.AskAsync("Cancelled in the preview");
        Check(test.Sent.Count == 0 && test.Screen.Cancels == 1 && !test.Memory.Consent.Covers([Alpha]),
            "a cancelled preview allows nothing");
    }

    private static async Task CheckFollowUpAsync()
    {
        var test = new Harness();
        await test.AskAsync("First");
        Check(test.Flow.Previous == "First", "the answered question");
        await test.AskAsync("Second", followUp: true);
        Check(test.Sent[^1].Question.Contains("Previous question: First") &&
            test.Sent[^1].Question.EndsWith("Second") && test.Flow.Previous == "Second", "follow-up");
        await test.AskAsync("Third");
        Check(test.Sent[^1].Question == "Third", "follow up is off");
        await test.AskAsync(new string('q', SharingPolicy.MaximumQuestion - 5), followUp: true);
        Check(test.Sent.Count == 3 && test.Screen.Status!.StartsWith("Shorten your follow-up"), "too long together");
        test.Flow.Reset();
        await test.AskAsync("Fresh", followUp: true);
        Check(test.Sent[^1].Question == "Fresh" && test.Flow.State == AskState.Answered, "a new question has no past");
    }

    private static async Task CheckOutcomesAsync()
    {
        var test = new Harness();
        test.Memory.Options = Selected(null);
        await test.AskAsync("Local");
        Check(test.Sent.Count == 0 && test.Screen.Previews.Count == 0 && test.Flow.State == AskState.Answered &&
            test.Screen.Draft == "", "local facts are the answer");
        test = new Harness();
        test.Memory.Rows.Clear();
        await test.AskAsync("Nothing");
        Check(test.Sent.Count == 0 && test.Screen.Draft == "Nothing" && test.Flow.State == AskState.Draft,
            "no evidence keeps the draft");
        await test.AskAsync("Waits", waitingOnly: true);
        Check(test.Sent.Count == 0 && test.Screen.Draft == "", "no wait clears the quick question");
        test = new Harness();
        test.Flow.Provider = (_, _) => throw new AskFailure("The provider timed out.");
        await test.AskAsync("Failing");
        Check(test.Flow.State == AskState.Failed && test.Screen.Status == "The provider timed out." &&
            test.Screen.Failures == 1 && test.Screen.Draft == "Failing", "provider failure");
    }

    private static async Task CheckCancelAsync()
    {
        var test = new Harness();
        var started = new TaskCompletionSource();
        test.Flow.Provider = async (_, token) =>
        {
            started.SetResult();
            await Task.Delay(Timeout.Infinite, token);
            return new("Late", []);
        };
        var pending = test.AskAsync("Slow");
        await started.Task;
        Check(test.Flow.Busy && test.Flow.State == AskState.Sending, "sending");
        await test.AskAsync("Second");
        Check(test.Screen.Starts == 1, "one question at a time");
        test.Flow.Cancel();
        await pending;
        Check(!test.Flow.Busy && test.Flow.State == AskState.Draft && test.Screen.Cancels == 1 &&
            test.Screen.Answers == 0, "cancelled");

        var late = new TaskCompletionSource<AskAnswer>(TaskCreationOptions.RunContinuationsAsynchronously);
        test.Flow.Provider = (_, _) => late.Task;
        pending = test.AskAsync("Cancelled provider");
        test.Flow.Cancel();
        late.SetException(new AskFailure("Stale failure"));
        await pending;
        Check(test.Screen.Cancels == 2 && test.Screen.Failures == 0 && test.Flow.State == AskState.Draft,
            "a late provider error cannot notify a re-enabled assistant");
    }

    private static void Check(bool success, string stage)
    {
        if (!success) throw new InvalidOperationException("Ask AL flow: " + stage);
    }

    private sealed class Harness
    {
        internal Harness()
        {
            Flow = new(Memory, Screen, _ => "Account")
            {
                Provider = (permit, _) =>
                {
                    Sent.Add(permit);
                    return Task.FromResult(new AskAnswer("Answer", permit.IsGlobal ? [] : [permit.Sources[0].Id]));
                }
            };
        }

        internal AskMemory Memory { get; } = new();
        internal Panel Screen { get; } = new();
        internal AskFlow Flow { get; }
        internal List<SharingPolicy.Permit> Sent { get; } = [];

        internal Task AskAsync(string question, bool followUp = false, bool waitingOnly = false, bool global = false,
            AskSubmission submission = AskSubmission.Default)
        {
            Screen.Draft = question;
            var filter = ActivityList.Filter(AssistantPage.Ask, Memory.Options.Ids, 0, "", balanced: true);
            return Flow.AskAsync(new(question, filter, followUp, waitingOnly, Global: global, Submission: submission));
        }
    }

    private sealed class Panel : IAskScreen
    {
        internal bool Accept = true;
        internal Action? DuringReview;
        internal string? Status;
        internal string Draft = "";
        internal int Starts, Answers, Failures, Cancels;
        internal List<string> Previews { get; } = [];
        internal List<string> Reports { get; } = [];

        public bool CanReview { get; set; } = true;
        public void Started() => Starts++;
        public IDisposable Progress(string caption) => new MemoryStream();
        public void ShowFacts(AskFacts facts) { }
        public void ShowStatus(string text) => Status = text;
        public void Report(string message) => Reports.Add(Status = message);

        public Task<bool> ReviewAsync(string preview)
        {
            Previews.Add(preview);
            DuringReview?.Invoke();
            return Task.FromResult(Accept);
        }

        public void ShowAnswer(AskAnswer answer, EvidencePacket evidence, string provider) => Answers++;

        public void ClearDraft(string? sent = null)
        {
            if (sent is null || Draft == sent) Draft = "";
        }

        public void Reported(bool failed)
        {
            if (failed) Failures++;
        }

        public void Cancelled() => Cancels++;
        public void Ended() { }
    }
}
