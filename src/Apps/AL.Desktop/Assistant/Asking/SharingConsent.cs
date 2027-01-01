namespace AL.Desktop;

/// <summary>The projects whose evidence the person allowed to share, for every window. Saving the project or model
/// settings, switching on automatic questions and closing AL end it.</summary>
internal sealed class SharingConsent
{
    private readonly HashSet<Guid> allowed = [];

    internal bool Covers(IEnumerable<Guid> projects) => projects.All(allowed.Contains);
    internal void Grant(IEnumerable<Guid> projects) => allowed.UnionWith(projects);
    internal void Expire() => allowed.Clear();

    /// <summary>An automatic question leaves without a look, so switching that on asks for consent again. A question
    /// is sent automatically only after a pause, so both voice options count.</summary>
    internal void VoiceChanged(AssistantVoiceOptions before, AssistantVoiceOptions after)
    {
        static bool Automatic(AssistantVoiceOptions voice) => voice is { AutoSubmit: true, EndOnPause: true };
        if (Automatic(after) && !Automatic(before)) Expire();
    }
}
