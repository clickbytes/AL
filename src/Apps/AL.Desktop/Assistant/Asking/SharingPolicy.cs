using System.Collections.Immutable;
using AL.Memory;

namespace AL.Desktop;

/// <summary>One request only. Quick actions and automatic STT keep the normal review rules.</summary>
internal enum AskSubmission { Default, Review, Send }

/// <summary>One question and what was found for it.</summary>
/// <param name="Scope">The projects that the person selected for this question.</param>
/// <param name="Question">As a provider would get it, from <see cref="SharingPolicy.Compose"/>.</param>
/// <param name="Recent">Rows of local memory.</param>
/// <param name="Waiting">The live waits of every window.</param>
/// <param name="CanReview">Whether the person can be shown a preview now.</param>
internal sealed record SharingRequest(AssistantOptions Options, IReadOnlyList<Guid> Scope, string Question,
    IReadOnlyList<ActivityItem> Recent, IReadOnlyList<ActivityItem> Waiting, bool WaitingOnly = false,
    bool IncludeDecisions = false, bool CanReview = true, bool RequireReview = false);

/// <summary>The evidence to show here, and either what may leave or why nothing does.</summary>
internal sealed record SharingDecision(EvidencePacket Evidence, SharingPolicy.Permit? Permit = null,
    string? Refusal = null, bool LocalOnly = false);

/// <summary>The only place that decides what may leave this computer for a provider.</summary>
internal static class SharingPolicy
{
    internal const int MaximumQuestion = AskEvidence.MaximumQuestion;
    internal const int MaximumSources = AskEvidence.MaximumSources;
    internal const int MaximumBytes = AskEvidence.MaximumBytes;
    internal const int MaximumSourceText = AskEvidence.MaximumSourceText;

    /// <summary>A follow-up takes the previous question along. Null when the two together are too long.</summary>
    internal static string? Compose(string question, string? previous)
    {
        if (previous is null) return question;
        var composed = $"Previous question: {previous}\nFollow-up (answer in this question's language): {question}";
        return composed.Length <= MaximumQuestion ? composed : null;
    }

    internal static SharingDecision Decide(SharingRequest request, SharingConsent consent) =>
        Permit.Decide(request, consent);

    internal static SharingDecision Global(AskProfile? provider, string question, bool canReview,
        AskSubmission submission = AskSubmission.Default) =>
        Permit.Global(provider, question, canReview, submission);

    /// <summary>What Settings says about the questions that go without a preview.</summary>
    internal static string WithoutPreview(string? provider) => provider is null
        ? "Local only: no question and no source leaves this computer."
        : "Enter opens a review. Send and Ctrl+Enter can send the final transcript before you read it. " +
            "In Global they send just this question, including the previous question if Follow up is on. " +
            "Automatic submission in Global always opens a review. " +
            $"For projects that you allowed in a preview, {provider} then gets without a new preview: your question, " +
            $"with the previous one while Follow up is on ({MaximumQuestion} characters at most), and up to " +
            $"{MaximumSources} sources ({MaximumBytes / 1024} KiB in all, {MaximumSourceText} characters each) from " +
            "the waiting panes and recorded activity of the projects and time range selected in Ask AL. Saving the " +
            "project and model settings, switching on automatic questions and closing AL end that permission. Other " +
            "projects and saved decisions show a preview first.";

    /// <summary>What may leave. Only the rules here can create one, so a provider gets nothing else.</summary>
    internal sealed class Permit
    {
        private readonly ActivityItem[] waiting;

        private Permit(AskProfile provider, string question, ImmutableArray<AskSource> sources,
            ImmutableArray<Guid> projects, ActivityItem[] waiting, bool needsPreview)
        {
            (Provider, Question, Sources, Projects) = (provider, question, sources, projects);
            this.waiting = waiting;
            NeedsPreview = needsPreview;
        }

        internal AskProfile Provider { get; }
        internal string Question { get; }
        internal ImmutableArray<AskSource> Sources { get; }
        internal ImmutableArray<Guid> Projects { get; }

        /// <summary>The person has to see the sources and allow them before anything is sent.</summary>
        internal bool NeedsPreview { get; }
        internal bool IsGlobal => Projects.IsEmpty;

        // A missing project or an empty result never implicitly turns into a general question.
        internal static SharingDecision Global(AskProfile? provider, string question, bool canReview, AskSubmission submission)
        {
            var empty = new EvidencePacket([], new Dictionary<string, ActivityItem>());
            if (provider is null)
                return new(empty, Refusal: "Choose an account in Settings for Global chat. Nothing sent.");
            if (!canReview) return new(empty, Refusal: "Review the Global question in Ask AL. Nothing sent.");
            return new(empty, new(provider, question, [], [], [], needsPreview: submission != AskSubmission.Send));
        }

        internal static SharingDecision Decide(SharingRequest request, SharingConsent consent)
        {
            var memory = request.Options.Ids;
            bool Selected(ActivityItem item) =>
                request.Scope.Contains(item.ProjectId) && memory.Contains(item.ProjectId);
            var waiting = request.Waiting.Where(Selected).ToArray();
            IEnumerable<ActivityItem> recent = request.WaitingOnly ? [] : request.Recent.Where(item =>
                Selected(item) && (request.IncludeDecisions || item.Kind != "decision"));
            var evidence = AssistantEvidence.Build(request.Options, recent, waiting);
            if (evidence.Sources.Length == 0)
                return new(evidence, Refusal: request.WaitingOnly
                    ? "No connected pane is reporting a wait right now."
                    : "No matching evidence. Check projects, time range and source access.");
            if (request.Options.Profile is not { } provider) return new(evidence, LocalOnly: true);
            var rows = evidence.Sources.Select(source => evidence.References[source.Id]).ToArray();
            var projects = rows.Select(row => row.ProjectId).Distinct().ToImmutableArray();
            var preview = request.RequireReview || !consent.Covers(projects) || rows.Any(row => row.Kind == "decision");
            if (preview && !request.CanReview)
                return new(evidence, Refusal: "Nothing sent. Ask again to review these sources.");
            return new(evidence, new(provider, request.Question, [.. evidence.Sources], projects, waiting, preview));
        }

        /// <summary>Everything that would leave, as it would leave.</summary>
        internal string Preview(string providerName) => IsGlobal
            ? $"{providerName} · Global · Nothing sent yet\n" +
              "The provider may process the text below in the cloud. No project activity, decisions or terminal " +
              "output are attached. Allow this question once?\n\n" + Question
            : $"{providerName} · {Sources.Length} selected · Nothing sent yet\n" +
            "The CLI may send this question and evidence to the cloud. Sharing is allowed for these projects until " +
            "you save the project or model settings, switch on automatic questions or close AL. Decisions always " +
            "need review. Sharing a CLI login with another process can require signing in again.\n\n" +
            Question + "\n\n" + string.Join("\n\n", Sources.Select(s => $"[{s.Id}] {s.Project}\n{s.Text}"));

        /// <summary>After the person allowed the preview.</summary>
        internal Permit Allow(SharingConsent consent)
        {
            if (!IsGlobal) consent.Grant(Projects);
            return new(Provider, Question, Sources, Projects, waiting, needsPreview: false);
        }

        /// <summary>Why this may not be sent any more, or null.</summary>
        /// <param name="unchanged">The settings and projects are still those that the sources came from.</param>
        internal string? Outdated(bool unchanged, Func<ActivityItem, bool> stillWaiting) =>
            !unchanged ? "The selected sources changed. Nothing sent."
            : waiting.Any(item => !stillWaiting(item))
                ? "A waiting pane changed. Ask again for current information."
                : null;
    }
}
