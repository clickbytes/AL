using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace AL.Desktop;

internal sealed class SettingsSearchBox : Border
{
    private readonly Action<SettingsTarget> navigate;
    private readonly IBrush background;
    private readonly IBrush text;
    private readonly IBrush muted;
    private readonly IBrush accent;
    private readonly IBrush border;
    private readonly TextBox query = new()
    {
        Name = "SettingsSearchQuery",
        Watermark = "Search settings",
        MinWidth = 0,
        MinHeight = 0,
        Height = 30
    };
    private readonly StackPanel resultList = new() { Name = "SettingsSearchResults", Spacing = 2 };
    private readonly StackPanel content = new() { Spacing = 5 };
    private readonly List<SettingsTarget> resultTargets = [];
    private string keyboardIndex = "";

    internal event Action? QueryChanged;

    internal SettingsSearchBox(Action<SettingsTarget> navigate, IBrush background, IBrush text, IBrush muted,
        IBrush accent, IBrush border)
    {
        this.navigate = navigate;
        this.background = background;
        this.text = text;
        this.muted = muted;
        this.accent = accent;
        this.border = border;
        Padding = new Thickness(0);
        Child = content;
        content.Children.Add(query);
        content.Children.Add(resultList);
        query.TextChanged += (_, _) =>
        {
            RefreshResults();
            QueryChanged?.Invoke();
        };
        query.KeyDown += OnQueryKeyDown;
        RefreshResults();
    }

    internal Control View => this;
    internal string Query => query.Text ?? "";

    internal void SetKeyboardIndex(string index)
    {
        index ??= "";
        if (string.Equals(keyboardIndex, index, StringComparison.Ordinal)) return;
        keyboardIndex = index;
        RefreshResults();
    }

    internal bool TryClear()
    {
        if (string.IsNullOrEmpty(query.Text)) return false;
        query.Clear();
        query.Focus();
        return true;
    }

    private void OnQueryKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape && TryClear()) e.Handled = true;
        else if (e.Key == Key.Enter && resultList.Children.Count > 0)
        {
            e.Handled = true;
            if (resultTargets.Count > 0) Navigate(resultTargets[0]);
        }
    }

    private void RefreshResults()
    {
        resultList.Children.Clear();
        resultTargets.Clear();
        var term = query.Text?.Trim();
        if (string.IsNullOrEmpty(term)) return;
        var matches = SettingsFieldCatalog.Find(term, keyboardIndex);
        foreach (var entry in matches)
        {
            resultTargets.Add(entry.Target);
            var button = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                Padding = new Thickness(8, 5),
                Background = background,
                Foreground = text,
                BorderBrush = border,
                BorderThickness = new Thickness(1),
                Content = new StackPanel
                {
                    Spacing = 1,
                    Children =
                    {
                        new TextBlock { Text = entry.Label, Foreground = accent },
                        new TextBlock { Text = entry.Breadcrumb, Foreground = muted, FontSize = 11 }
                    }
                }
            };
            WorkspaceButtonStyle.Mark(button, WorkspaceButtonVariant.Secondary);
            Avalonia.Automation.AutomationProperties.SetName(button, entry.Label + " · " + entry.Breadcrumb);
            button.Click += (_, _) => Navigate(entry.Target);
            resultList.Children.Add(button);
        }
        if (matches.Count == 0)
            resultList.Children.Add(new TextBlock { Text = "No settings found", Foreground = muted, Margin = new Thickness(8, 4) });
    }

    private void Navigate(SettingsTarget target)
    {
        query.Clear();
        navigate(target);
    }

}
