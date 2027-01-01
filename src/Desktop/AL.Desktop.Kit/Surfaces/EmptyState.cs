using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>A page without content: an icon, one sentence and one action, centred.</summary>
internal sealed class EmptyState : StackPanel
{
    private readonly TextBlock sentence;

    internal EmptyState(WorkspaceIcon icon, string sentence, Button action, IBrush muted)
    {
        Spacing = 12;
        Margin = new Thickness(0, 16);
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Center;
        var picture = WorkspaceStyle.Icon(icon);
        picture.SetValue(TextElement.ForegroundProperty, muted);
        picture.HorizontalAlignment = HorizontalAlignment.Center;
        this.sentence = WorkspaceStyle.Label(sentence, muted);
        this.sentence.TextAlignment = TextAlignment.Center;
        action.HorizontalAlignment = HorizontalAlignment.Center;
        Children.Add(picture);
        Children.Add(this.sentence);
        Children.Add(action);
    }

    internal string Sentence
    {
        set => sentence.Text = value;
    }
}
