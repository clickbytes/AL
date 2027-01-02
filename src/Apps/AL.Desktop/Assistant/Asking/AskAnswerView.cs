using AL.Memory;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>What was found, what the provider answered and the question it belongs to.</summary>
internal sealed class AskAnswerView
{
    private readonly SelectableTextBlock response;
    private readonly TextBlock speaker;
    private readonly StackPanel transcript;
    private readonly IBrush background;
    private bool floating;
    private int dockHeight = 175;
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
        background = look.Background;
        LastQuestion = new TextBlock
        {
            Name = "AssistantLastQuestion", Foreground = look.Accent, TextWrapping = TextWrapping.Wrap,
            FontSize = 16, IsVisible = false
        };
        speaker = AssistantLook.Label("AL", look.Accent);
        speaker.FontWeight = FontWeight.SemiBold;
        speaker.FontSize = 15;
        speaker.Margin = new Thickness(0, 10, 0, 0);
        speaker.IsVisible = false;
        transcript = new StackPanel { Spacing = 6, Children = { LastQuestion, speaker, response } };
        Scroll = new ScrollViewer { Name = "AssistantTranscript", Content = transcript, MaxHeight = dockHeight,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, IsVisible = false };
        // A new reply can grow inside an unchanged viewport. Recompute the extent even
        // when neither the viewport nor the available space for the presenter changes.
        response.SizeChanged += (_, _) => Scroll.Presenter?.InvalidateArrange();
        LastQuestion.SizeChanged += (_, _) => Scroll.Presenter?.InvalidateArrange();
    }

    internal void SetLayout(bool popup, FontFamily font)
    {
        floating = popup;
        Grid.SetRow(Scroll, popup ? 1 : 0);
        Scroll.Background = popup ? background : null;
        Scroll.MaxHeight = popup ? double.PositiveInfinity : dockHeight;
        Scroll.MinHeight = popup ? 90 : 0;
        transcript.Margin = popup ? new Thickness(16, 12) : default;
        response.FontSize = popup ? 16 : WorkspaceStyle.FontSize;
        if (popup) LastQuestion.FontFamily = response.FontFamily = font;
        else response.ClearValue(TextBlock.FontFamilyProperty);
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
        LastQuestion.Text = question is null ? null : "› " + question;
        LastQuestion.IsVisible = floating && Showing && question is not null && !recording;
        speaker.IsVisible = floating && !string.IsNullOrEmpty(response.Text);
        Scroll.IsVisible = Showing && !recording && (LastQuestion.IsVisible || !string.IsNullOrEmpty(response.Text));
    }

    private void Show(string text, int height)
    {
        response.Text = text;
        dockHeight = height;
        if (!floating) Scroll.MaxHeight = height;
        Scroll.Offset = default;
    }
}
