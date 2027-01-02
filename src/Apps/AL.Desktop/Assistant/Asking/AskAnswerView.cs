using AL.Memory;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>What was found, what the provider answered and the question it belongs to.</summary>
internal sealed class AskAnswerView
{
    private readonly SelectableTextBlock response;
    private readonly Dictionary<(Guid Project, string Key), string> citations = [];

    internal TextBlock Status { get; }
    internal ScrollViewer Scroll { get; }
    internal TextBlock LastQuestion { get; }
    /// <summary>Facts or an answer are on screen.</summary>
    internal bool Showing { get; private set; }

    internal AskAnswerView(AssistantLook look)
    {
        Status = AssistantLook.Label("", look.Muted);
        Status.Name = "AssistantStatus";
        AutomationProperties.SetLiveSetting(Status, AutomationLiveSetting.Polite);
        response = new SelectableTextBlock
        {
            Name = "AssistantResponse", TextWrapping = TextWrapping.Wrap, Foreground = look.Text,
            FontSize = WorkspaceStyle.FontSize
        };
        Scroll = new ScrollViewer { Content = response, MaxHeight = 235, IsVisible = false };
        LastQuestion = new TextBlock
        {
            Name = "AssistantLastQuestion", Foreground = look.Muted, TextWrapping = TextWrapping.Wrap, MaxLines = 2,
            TextTrimming = TextTrimming.CharacterEllipsis, IsVisible = false
        };
    }

    /// <summary>The source ID of a row that the answer can name, or null.</summary>
    internal string? Cite(ActivityItem item) => citations.GetValueOrDefault((item.ProjectId, item.Key));

    internal void Clear()
    {
        Showing = false;
        Scroll.IsVisible = false;
        response.Text = null;
        citations.Clear();
        Status.Text = "";
    }

    internal void ShowFacts(AskFacts facts)
    {
        var packet = facts.Evidence;
        Showing = true;
        foreach (var source in packet.Sources)
        {
            var row = packet.References[source.Id];
            citations[(row.ProjectId, row.Key)] = source.Id;
        }
        var text = facts.WaitingOnly
            ? string.Join("\n", packet.Sources.Select(s => $"{s.Project} · {packet.References[s.Id].Title} [{s.Id}]"))
            : AssistantEvidence.Overview(facts.Options, facts.History, packet);
        Show(text, height: 110);
        Scroll.IsVisible = !string.IsNullOrEmpty(text);
    }

    internal void ShowAnswer(string text)
    {
        Showing = true;
        Show(text, height: 175);
        Scroll.IsVisible = true;
    }

    internal void Sync(bool floating, bool recording, string? question)
    {
        Scroll.IsVisible = Showing && !recording && !string.IsNullOrEmpty(response.Text);
        LastQuestion.Text = question;
        LastQuestion.IsVisible = floating && Showing && question is not null && !recording;
    }

    private void Show(string text, int height)
    {
        response.Text = text;
        Scroll.MaxHeight = height;
        Scroll.Offset = default;
    }
}
