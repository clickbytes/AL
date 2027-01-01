using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed class WindowThemePicker(Window owner, IDialogs dialogs, IWindowLife life, WindowTheme theme,
    ThemeBrushes brushes, Action<TerminalTheme> applyTheme, Action changed)
{
    private static TextBlock Label(string text, double size, IBrush brush, FontWeight weight = FontWeight.Normal) =>
        new() { Text = text, FontSize = size, Foreground = brush, FontWeight = weight, TextTrimming = TextTrimming.CharacterEllipsis };

    /// <summary>Gives this window a theme of its own, or lets it follow Settings with null.</summary>
    internal void CommitTheme(TerminalTheme? own)
    {
        var before = theme.Selection.Own;
        theme.Selection.Commit(own);
        if (theme.Shown != theme.Committed) applyTheme(theme.Committed);
        if (before != own) changed();
    }

    internal async Task ChooseTheme()
    {
        if (life.Ending || theme.Selection.Previewing) return;
        var before = theme.Selection.Own;
        var themes = TerminalTheme.All.ToArray();
        var choices = new ListBox
        {
            Name = "ThemeChoices",
            Background = brushes.Surface,
            Foreground = brushes.Text
        };
        var screen = owner.Screens.ScreenFromWindow(owner);
        if (screen is not null)
            choices.MaxHeight = Math.Max(90, screen.WorkingArea.Height / screen.Scaling - 120);
        AutomationProperties.SetName(choices, "Terminal themes");
        choices.Items.Add(new ListBoxItem { Content = Label("Use the theme from Settings", 14, brushes.Text) });
        // The first row follows Settings; the rows after it are the themes.
        ThemeChoice? Chosen() => choices.SelectedIndex switch
        {
            < 0 => null,
            0 => new ThemeChoice(null),
            var index => new ThemeChoice(themes[index - 1])
        };
        foreach (var sampleTheme in themes)
        {
            var sample = new Border
            {
                Background = Brush.Parse(sampleTheme.Background),
                BorderBrush = Brush.Parse(sampleTheme.Border),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(0),
                Padding = new Thickness(6, 2),
                Margin = new Thickness(12, 0, 0, 0),
                Child = Label("Aa", 13, Brush.Parse(sampleTheme.Accent), FontWeight.SemiBold)
            };
            DockPanel.SetDock(sample, Dock.Right);
            choices.Items.Add(new ListBoxItem
            {
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Content = new DockPanel
                {
                    Children = { sample, Label(sampleTheme.Name, 14, brushes.Text) }
                }
            });
        }
        choices.SelectedIndex = before is null ? 0 : Array.IndexOf(themes, before) + 1;
        choices.MaxHeight = Math.Max(100, Math.Min(280, owner.Bounds.Height - 145));
        var cancel = WorkspaceButtonStyle.CreateAction("Cancel", WorkspaceButtonVariant.Secondary);
        cancel.Name = "CancelTheme";
        var apply = WorkspaceButtonStyle.CreateAction("Apply", WorkspaceButtonVariant.Primary);
        apply.Name = "ApplyTheme";
        apply.IsEnabled = choices.SelectedIndex >= 0;
        cancel.IsCancel = true;
        apply.IsDefault = true;
        var dialog = new Window
        {
            Title = "Theme for this window",
            Width = 350,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            RequestedThemeVariant = owner.RequestedThemeVariant,
            Background = brushes.Surface,
            Content = new StackPanel
            {
                Margin = new Thickness(16), Spacing = 12,
                Children =
                {
                    new ScrollEdgeShadows(choices),
                    new StackPanel
                    {
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Orientation = Orientation.Horizontal,
                        Spacing = 8,
                        Children = { cancel, apply }
                    }
                }
            }
        };
        choices.SelectionChanged += (_, _) =>
        {
            apply.IsEnabled = choices.SelectedIndex >= 0;
            if (Chosen() is { } choice) applyTheme(choice.Own ?? theme.Selection.Settings);
        };
        void FocusChoice()
        {
            if (choices.SelectedItem is ListBoxItem item) item.Focus();
            else choices.Focus();
        }
        cancel.Click += (_, _) => dialogs.Close(dialog, false);
        apply.Click += (_, _) => dialogs.Close(dialog, true);
        await theme.Selection.PreviewAsync(async () =>
        {
            if (!await dialogs.ShowAsync<bool>(dialog, FocusChoice) || life.Ending) return null;
            return Chosen();
        }, next =>
        {
            if (!life.Ending && next != theme.Shown) applyTheme(next);
        });
        if (!life.Ending && theme.Selection.Own != before) changed();
    }
}
