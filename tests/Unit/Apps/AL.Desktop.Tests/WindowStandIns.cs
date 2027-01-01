using AL.Desktop;
using Avalonia.Media;

// The contract of a window without a window: each keeps what it was told, and the check says what it answers.

internal sealed class StandInNotices : INotices
{
    private readonly List<(string Text, NoticeSeverity Severity, NoticeAction? Action)> posted = [];

    // Without the thread of an interface a notice can come from any thread.
    internal IReadOnlyList<string> Texts { get { lock (posted) return [.. posted.Select(notice => notice.Text)]; } }
    internal NoticeAction? LastAction => posted[^1].Action;
    internal NoticeSeverity LastSeverity => posted[^1].Severity;

    public void Post(string text, NoticeSeverity severity, NoticeAction? action = null)
    {
        lock (posted) posted.Add((text, severity, action));
    }
}

internal sealed class StandInActivity : IActivity
{
    internal List<string> Begun { get; } = [];
    internal int Running { get; private set; }

    public IDisposable Begin(string message)
    {
        Begun.Add(message);
        Running++;
        return new End(this);
    }

    private sealed class End(StandInActivity owner) : IDisposable
    {
        public void Dispose() => owner.Running--;
    }
}

internal sealed class StandInPicker : IToolPicker
{
    internal string? Title { get; private set; }
    internal string? Initial { get; private set; }
    internal string? Inspected { get; private set; }
    internal IReadOnlyList<ToolChoice> Choices { get; private set; } = [];

    internal Task ChooseAsync(string title) => Choices.Single(choice => choice.Title == title).Run();

    public Task ShowAsync(string title, IReadOnlyList<ToolChoice> choices, Func<bool> current,
        string hint = "Filter…", string? initial = null)
    {
        (Title, Choices, Initial) = (title, choices, initial);
        return Task.CompletedTask;
    }

    public Task InspectAsync(string title, string text, Color? color = null)
    {
        Inspected = text;
        return Task.CompletedTask;
    }
}

internal sealed class StandInActivePane(SessionController controller) : IActivePane
{
    /// <summary>What a capture says from now on.</summary>
    internal bool Current { get; set; } = true;

    public SessionController Controller => controller;
    public TerminalView Terminal => throw new InvalidOperationException("This check has no terminal view.");
    public Func<bool> Capture() => () => Current;
}

internal sealed class StandInNavigator : INavigator
{
    internal List<Guid> Shown { get; } = [];

    public Task ShowTerminalAsync(Guid sessionId)
    {
        Shown.Add(sessionId);
        return Task.CompletedTask;
    }
}
