using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed record SettingsBrushes(SolidColorBrush Text, SolidColorBrush Muted, SolidColorBrush Accent,
    SolidColorBrush Border, SolidColorBrush Alert);

/// <summary>
/// One page of Settings: its heading, "Reset this page" and the controls under them. A new option is a control that
/// the page creates, reports through <see cref="Edit"/>, shows in <see cref="Show"/> and returns from
/// <see cref="Field"/>.
/// </summary>
internal abstract class SettingsPage : StackPanel
{
    private readonly Button? reset;
    private bool showing;

    protected SettingsPage(string pageId, SettingsBrushes brushes, bool resettable = true)
    {
        PageId = pageId;
        Brushes = brushes;
        Name = "SettingsContent_" + pageId;
        Spacing = 14;
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        header.Children.Add(new TextBlock
        {
            Text = SettingsNavigation.Pages[SettingsNavigation.IndexOf(pageId)].Label, Foreground = brushes.Text,
            FontSize = WorkspaceStyle.FontSize + 6, FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap
        });
        if (resettable)
        {
            reset = WorkspaceButtonStyle.CreateOutline("Reset this page", brushes.Text, brushes.Border,
                "SettingsReset_" + pageId);
            WorkspaceButtonStyle.SetIcon(reset, WorkspaceIcon.Reset);
            reset.Click += (_, _) => ResetRequested?.Invoke(PageId);
            Grid.SetColumn(reset, 1);
            header.Children.Add(reset);
        }
        Children.Add(header);
    }

    internal string PageId { get; }
    protected SettingsBrushes Brushes { get; }

    internal event Action<SettingsTarget, object?>? FieldEdited;
    internal event Action<string>? ResetRequested;

    /// <summary>Shows the stored values again. Nothing that this changes counts as an edit.</summary>
    /// <param name="changed">The values differ from the last call. Typed text is only replaced then.</param>
    internal void Show(SettingsPresentation state, bool changed)
    {
        showing = true;
        try { Render(state, changed); }
        finally { showing = false; }
    }

    internal Control? FindField(string fieldId) => fieldId == PageId + ".reset" ? reset : Field(fieldId);

    protected abstract void Render(SettingsPresentation state, bool changed);
    protected abstract Control? Field(string fieldId);

    protected void Edit(string fieldId, object? value)
    {
        if (!showing) FieldEdited?.Invoke(new SettingsTarget(PageId, fieldId), value);
    }

    protected Border AddSection(string? heading, params Control[] children)
    {
        var content = new StackPanel { Spacing = 10 };
        if (heading is not null) content.Children.Add(WorkspaceStyle.SectionHeading(heading, Brushes.Accent));
        foreach (var child in children) content.Children.Add(child);
        var section = new Border
        {
            BorderBrush = Brushes.Border, BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(0, 0, 0, 14), Child = content
        };
        Children.Add(section);
        return section;
    }

    protected TextBlock Label(string value, IBrush color) => new()
    {
        Text = value, Foreground = color, FontSize = WorkspaceStyle.FontSize,
        VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap
    };

    protected Button OutlineButton(string content, string name, Action action)
    {
        var button = WorkspaceButtonStyle.CreateOutline(content, Brushes.Text, Brushes.Border, name);
        button.Click += (_, _) => action();
        return button;
    }

    protected CheckBox Option(string content, string name, string fieldId)
    {
        var option = new CheckBox { Content = content, Name = name, Foreground = Brushes.Text };
        option.Click += (_, _) => Edit(fieldId, option.IsChecked == true);
        return option;
    }

    protected static void Mark(Button button, bool current, IBrush accent, IBrush border)
    {
        button.BorderBrush = current ? accent : border;
        button.BorderThickness = new Thickness(current ? 2 : 1);
    }
}
