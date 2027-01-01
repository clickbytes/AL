using AL.Desktop;
using AL.Memory;
using static AskMemory;

/// <summary>Every path on which text can leave for a provider, allowed and refused, without a window.</summary>
internal static class SharingPolicyChecks
{
    internal static void Run()
    {
        CheckTypedQuestion();
        CheckOtherWindows();
        CheckExpiry();
        CheckDecisions();
        CheckWaits();
        CheckRefusals();
        CheckFollowUp();
        CheckAfterPreview();
        CheckSettingsText();
        Console.WriteLine("PASS Ask AL sharing policy: consent, other windows, expiry, decisions, waits, follow-up, " +
            "changes after the preview and the settings text");
    }

    private static void CheckTypedQuestion()
    {
        var consent = new SharingConsent();
        var decision = Decide(consent, [Alpha, Beta], [Row(Alpha, "one"), Row(Beta, "two")]);
        var permit = decision.Permit!;
        Check(permit is { NeedsPreview: true, Question: "What changed?", Sources.Length: 2 } &&
            permit.Provider == Profile && permit.Projects.Order().SequenceEqual(new[] { Alpha, Beta }.Order()),
            "no consent needs a preview of both projects");
        var preview = permit.Preview("Account");
        Check(preview.StartsWith("Account · 2 selected · Nothing sent yet") && preview.Contains("What changed?") &&
            permit.Sources.All(source => preview.Contains($"[{source.Id}] {source.Project}\n{source.Text}")),
            "the preview shows the question and every source as sent");
        Check(!consent.Covers([Alpha]), "looking at a preview allows nothing");
        var allowed = permit.Allow(consent);
        Check(!allowed.NeedsPreview && allowed.Sources.SequenceEqual(permit.Sources) && allowed.Question ==
            permit.Question && consent.Covers([Alpha, Beta]), "allowing keeps exactly what was shown");
        Check(Decide(consent, [Alpha, Beta], [Row(Alpha, "one")]).Permit is { NeedsPreview: false },
            "an allowed project needs no second preview");
        Check(!typeof(SharingPolicy.Permit).GetConstructors(System.Reflection.BindingFlags.Instance |
            System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic)
            .Any(constructor => !constructor.IsPrivate), "nothing else can make a permit");
    }

    private static void CheckOtherWindows()
    {
        var consent = new SharingConsent();
        consent.Grant([Alpha]);
        var outside = new[] { Row(Beta, "beta"), Row(Elsewhere, "elsewhere") };
        var waits = new[] { Wait(Alpha, "here"), Wait(Beta, "other-window"), Wait(Elsewhere, "unknown-window") };
        var alpha = Decide(consent, [Alpha], [Row(Alpha, "alpha"), .. outside], waits);
        Check(alpha.Permit is { NeedsPreview: false, Sources.Length: 2 } && alpha.Evidence.References.Values
            .All(row => row.ProjectId == Alpha), "only the selected project, also with waits of other windows");
        Check(Decide(consent, [Alpha, Elsewhere], [.. outside], [.. waits]).Permit!.Sources
            .All(source => source.Project != "Unknown project"), "a project outside the memory never leaves");
        var both = Decide(consent, [Alpha, Beta], [Row(Alpha, "alpha")], [Wait(Beta, "other-window")]);
        Check(both.Permit is { NeedsPreview: true }, "consent for one project does not cover another window's");
    }

    private static void CheckExpiry()
    {
        var consent = new SharingConsent();
        Decide(consent, [Alpha], [Row(Alpha, "one")]).Permit!.Allow(consent);
        var quiet = new AssistantVoiceOptions();
        consent.VoiceChanged(quiet, quiet with { Volume = 50, ListenOnOpen = true });
        consent.VoiceChanged(quiet with { AutoSubmit = true }, quiet);
        consent.VoiceChanged(quiet, quiet with { AutoSubmit = true, EndOnPause = false });
        Check(Decide(consent, [Alpha], [Row(Alpha, "one")]).Permit is { NeedsPreview: false },
            "cues, switching automatic questions off and a setting that sends nothing keep consent");
        consent.VoiceChanged(quiet with { AutoSubmit = true, EndOnPause = false }, quiet with { AutoSubmit = true });
        Check(Decide(consent, [Alpha], [Row(Alpha, "one")]).Permit is { NeedsPreview: true },
            "a pause that now sends asks again");
        consent.Grant([Alpha]);
        consent.VoiceChanged(quiet, quiet with { AutoSubmit = true });
        Check(Decide(consent, [Alpha], [Row(Alpha, "one")]).Permit is { NeedsPreview: true },
            "switching automatic questions on asks again");
        consent.Grant([Alpha]);
        consent.Expire();
        Check(Decide(consent, [Alpha], [Row(Alpha, "one")]).Permit is { NeedsPreview: true }, "expired approval");
    }

    private static void CheckDecisions()
    {
        var consent = new SharingConsent();
        consent.Grant([Alpha]);
        var rows = new[] { Row(Alpha, "one"), Row(Alpha, "private", "decision") };
        var without = Decide(consent, [Alpha], rows);
        Check(without.Permit is { NeedsPreview: false, Sources.Length: 1 }, "decisions stay local unless included");
        var with = Decide(consent, [Alpha], rows, decisions: true);
        Check(with.Permit is { NeedsPreview: true, Sources.Length: 2 }, "a decision always needs a preview");
        Check(Decide(consent, [Alpha], rows, decisions: true, canReview: false) is { Permit: null, Refusal: not null },
            "a hidden panel cannot send a decision");
    }

    private static void CheckWaits()
    {
        var consent = new SharingConsent();
        var rows = new[] { Row(Alpha, "history"), Row(Alpha, "note", "decision") };
        var waiting = Decide(consent, [Alpha], rows, [Wait(Alpha, "pane")], waitingOnly: true, decisions: true);
        Check(waiting.Permit is { Sources: [{ Waiting: true }] }, "What's waiting? takes only the waits");
        Check(Decide(consent, [Alpha], rows, waitingOnly: true) is
            { Permit: null, Refusal: "No connected pane is reporting a wait right now." }, "nothing waits");
    }

    private static void CheckRefusals()
    {
        var consent = new SharingConsent();
        Check(Decide(consent, [Alpha], []) is { Permit: null, Refusal: { } none } && none.StartsWith("No matching"),
            "no evidence");
        Check(Decide(consent, [], [Row(Alpha, "one")]).Permit is null, "no selected project");
        Check(Decide(consent, [Alpha], [Row(Alpha, "one")], canReview: false) is
            { Permit: null, Refusal: "Nothing sent. Ask again to review these sources." }, "no window for a preview");
        consent.Grant([Alpha]);
        Check(Decide(consent, [Alpha], [Row(Alpha, "one")], canReview: false).Permit is { NeedsPreview: false },
            "an allowed project goes while the panel is hidden");
        var local = Decide(consent, [Alpha], [Row(Alpha, "one")], options: Selected(null));
        Check(local is { Permit: null, LocalOnly: true, Refusal: null, Evidence.Sources.Length: 1 },
            "Local only shows the facts and sends nothing");
    }

    private static void CheckFollowUp()
    {
        Check(SharingPolicy.Compose("Next", null) == "Next", "a new question goes alone");
        var composed = SharingPolicy.Compose("Next", "First")!;
        Check(composed == "Previous question: First\nFollow-up (answer in this question's language): Next",
            "a follow-up takes the previous question along");
        var longQuestion = new string('q', SharingPolicy.MaximumQuestion - 10);
        Check(SharingPolicy.Compose(longQuestion, "First") is null, "too long together");
        Check(SharingPolicy.Compose(longQuestion, null) == longQuestion, "a long new question is not cut");
    }

    private static void CheckAfterPreview()
    {
        var consent = new SharingConsent();
        var wait = Wait(Alpha, "pane");
        var decision = Decide(consent, [Alpha], [Row(Alpha, "one")], [wait]);
        var permit = decision.Permit!.Allow(consent);
        Check(permit.Outdated(unchanged: true, _ => true) is null, "nothing changed");
        Check(permit.Outdated(unchanged: false, _ => true) == "The selected sources changed. Nothing sent.",
            "a source changed after the preview");
        Check(permit.Outdated(unchanged: true, row => row != wait) ==
            "A waiting pane changed. Ask again for current information.", "a wait ended after the preview");
        decision.Evidence.Sources[0] = decision.Evidence.Sources[0] with { Text = "changed" };
        Check(permit.Sources.All(source => source.Text != "changed"), "what was shown cannot change afterwards");
    }

    private static void CheckSettingsText()
    {
        var text = SharingPolicy.WithoutPreview("Account · model");
        Check(text.Contains("Account · model") && text.Contains($"{SharingPolicy.MaximumSources} sources") &&
            text.Contains($"{SharingPolicy.MaximumBytes / 1024} KiB") &&
            text.Contains($"{SharingPolicy.MaximumSourceText} characters each") &&
            text.Contains($"{SharingPolicy.MaximumQuestion} characters at most") && text.Contains("Follow up"),
            "Settings says to whom and how much goes without a preview");
        Check(SharingPolicy.WithoutPreview(null).StartsWith("Local only"), "nothing leaves without a provider");
    }

    private static SharingDecision Decide(SharingConsent consent, Guid[] scope, ActivityItem[] rows,
        ActivityItem[]? waiting = null, bool waitingOnly = false, bool decisions = false, bool canReview = true,
        AssistantOptions? options = null) => SharingPolicy.Decide(new(options ?? Selected(Profile), scope,
            "What changed?", rows, waiting ?? [], waitingOnly, decisions, canReview), consent);

    private static void Check(bool success, string stage)
    {
        if (!success) throw new InvalidOperationException("Ask AL sharing: " + stage);
    }
}
