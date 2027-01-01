using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;
using AL.Commands;

namespace AL.Desktop;

internal sealed class CommandsPanel : OverlaySurface
{
    /// <summary>The one name of the console, wherever a person reads it.</summary>
    internal const string ConsoleName = "AL command console";
    private const string Example = "terminal.style.theme = \"Midnight\"";
    private const string Hint = "Change a window or pane setting by typing it. Example: " + Example;

    private readonly TextBlock scopeLabel = new()
        { FontWeight = FontWeight.SemiBold, FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBox input = new()
    {
        Name = "CommandsInput", Watermark = Example, MaxLength = AlcParser.MaximumLength,
        FontFamily = new FontFamily("Consolas"), FontSize = 14, Height = 26, MinHeight = 0,
        Padding = new Thickness(8, 0), VerticalContentAlignment = VerticalAlignment.Center, CornerRadius = new()
    };
    private readonly ListBox suggestions = new()
        { Name = "CommandsSuggestions", FontFamily = new FontFamily("Consolas"), FontSize = 12 };
    private readonly TextBlock output = new() { Name = "CommandsOutput", TextWrapping = TextWrapping.Wrap, FontSize = 12 };
    private readonly BusyIndicator activity;
    private readonly SolidColorBrush activityInk = new();
    private readonly Button previewButton = EntryButton("PreviewCommand", "Preview");
    private readonly Button executeButton = EntryButton("ExecuteCommand", "Execute");
    private readonly Button clearHistoryButton = EntryButton("ClearCommandsHistory", "Clear history");
    private readonly Button closeButton = EntryButton("CloseCommands", "Close");
    private readonly Border entry;
    private readonly ScrollViewer results;
    private readonly ScrollEdgeShadows scrollEdges;
    private Func<string, IReadOnlyList<string>>? suggest;
    private Func<string, string>? preview;
    private Func<string, Task<CommandOutcome>>? execute;
    private Func<IReadOnlyList<string>>? history;
    private Func<bool>? hasHistory;
    private Action? clearHistory;
    private string? recalledText;
    private string draft = "";
    private int historyIndex = -1;
    private string? prepared;
    private bool running;
    private long scopeRevision;

    public event Action? Dismissed;
    /// <summary>How an executed command ended. Preview and scope text stays in the panel.</summary>
    internal event Action<CommandOutcome>? Executed;
    public bool CanOpen => !IsVisible && !running;

    public CommandsPanel()
    {
        IsVisible = false;
        VerticalAlignment = VerticalAlignment.Bottom;
        BorderThickness = new Thickness(0, 1, 0, 0);
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle);
        AutomationProperties.SetName(input, "AL command");
        AutomationProperties.SetHelpText(input, "Use Up and Down to recall commands, Tab to complete, and Enter to preview.");
        AutomationProperties.SetName(suggestions, "Command suggestions");
        AutomationProperties.SetLiveSetting(output, AutomationLiveSetting.Polite);
        suggestions.Styles.Add(new Style(selector => selector.OfType<ListBoxItem>())
        {
            Setters =
            {
                new Setter(HeightProperty, 20d), new Setter(MinHeightProperty, 0d),
                new Setter(ListBoxItem.PaddingProperty, new Thickness(8, 0)),
                new Setter(ListBoxItem.VerticalContentAlignmentProperty, VerticalAlignment.Center)
            }
        });
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto") };
        scopeLabel.Margin = new Thickness(8, 0);
        scopeLabel.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(clearHistoryButton, 1);
        Grid.SetColumn(closeButton, 2);
        header.Children.Add(scopeLabel);
        header.Children.Add(clearHistoryButton);
        header.Children.Add(closeButton);

        header.Margin = new Thickness(4, 3);
        var entryRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), Margin = new Thickness(8, 6) };
        previewButton.Margin = executeButton.Margin = new Thickness(6, 0, 0, 0);
        Grid.SetColumn(previewButton, 1);
        Grid.SetColumn(executeButton, 2);
        entryRow.Children.Add(input);
        entryRow.Children.Add(previewButton);
        entryRow.Children.Add(executeButton);
        entry = new Border { Child = entryRow, BorderThickness = new Thickness(0, 1, 0, 0) };
        DockPanel.SetDock(header, Dock.Top);
        DockPanel.SetDock(entry, Dock.Bottom);
        output.Margin = new Thickness(8, 4);
        activity = new BusyIndicator(activityInk, output) { Name = "CommandActivity" };
        results = new ScrollViewer { Content = new StackPanel { Children = { activity, suggestions } } };
        scrollEdges = new ScrollEdgeShadows(results);
        Child = new DockPanel
        {
            Children = { header, entry, scrollEdges }
        };
        input.TextChanged += (_, _) => UpdateInput();
        suggestions.AddHandler(PointerReleasedEvent, (_, e) =>
        {
            if (e.InitialPressMouseButton == MouseButton.Left && e.Source is Visual source &&
                source.FindAncestorOfType<ListBoxItem>(includeSelf: true)?.Content is string command)
                AcceptSuggestion(command);
        }, Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
        closeButton.Click += (_, _) => Dismiss();
        previewButton.Click += (_, _) => Preview();
        executeButton.Click += async (_, _) => await ExecuteAsync();
        clearHistoryButton.Click += (_, _) =>
        {
            clearHistory?.Invoke();
            ResetRecall();
            UpdateInput();
            Say("Command history cleared.");
            input.Focus();
        };
    }

    private static Button EntryButton(string name, string content) => new()
    {
        Name = name, Content = content, Height = 26, MinHeight = 0, FontSize = 12,
        Padding = new Thickness(8, 0), CornerRadius = new(), VerticalContentAlignment = VerticalAlignment.Center
    };

    public void SetColors(IBrush surface, IBrush border, IBrush text, IBrush accent)
    {
        Background = input.Background = suggestions.Background = surface;
        BorderBrush = accent;
        entry.BorderBrush = border;
        input.Foreground = suggestions.Foreground = output.Foreground =
            previewButton.Foreground = clearHistoryButton.Foreground = closeButton.Foreground = text;
        clearHistoryButton.Background = closeButton.Background = previewButton.Background = Brushes.Transparent;
        clearHistoryButton.BorderThickness = closeButton.BorderThickness = new Thickness(0);
        previewButton.BorderThickness = new Thickness(1);
        previewButton.BorderBrush = input.BorderBrush = border;
        executeButton.Background = accent;
        executeButton.Foreground = surface;
        scopeLabel.Foreground = accent;
        if (accent is ISolidColorBrush brush) activityInk.Color = brush.Color;
    }

    internal void ApplyAppearance(ResolvedAppearance appearance)
    {
        ArgumentNullException.ThrowIfNull(appearance);
        var roles = appearance.Roles;
        var surface = Brush.Parse(roles.OverlayBackground);
        var border = Brush.Parse(roles.OverlayBorder);
        var text = Brush.Parse(roles.Text);
        activityInk.Color = Color.Parse(roles.Text);
        Background = surface;
        BorderBrush = border;
        BorderThickness = new Thickness(0, 1, 0, 0);
        SetElevation(appearance, upward: true);
        scrollEdges.SetAppearance(appearance);
        entry.Background = surface;
        entry.BorderBrush = border;
        input.Background = suggestions.Background = surface;
        input.Foreground = suggestions.Foreground = output.Foreground = text;
        scopeLabel.Foreground = Brush.Parse(roles.Caption);
        input.FontFamily = suggestions.FontFamily = new FontFamily(appearance.TerminalFamily);
        output.FontFamily = new FontFamily(appearance.UiFamily);
    }

    internal void Open(string scope, Func<string, IReadOnlyList<string>> suggest,
        Func<IReadOnlyList<string>> history, Func<bool> hasHistory, Action clearHistory,
        Func<string, string> preview, Func<string, Task<CommandOutcome>> execute)
    {
        if (!CanOpen) return;
        this.suggest = suggest;
        this.history = history;
        this.hasHistory = hasHistory;
        this.clearHistory = clearHistory;
        this.preview = preview;
        this.execute = execute;
        scopeLabel.Text = $"{ConsoleName} · {scope}";
        input.Text = "";
        IsVisible = true;
        UpdateInput();
        input.Focus();
    }

    public void Dismiss()
    {
        if (!IsVisible) return;
        IsVisible = false;
        scopeRevision++;
        prepared = null;
        suggest = null;
        preview = null;
        execute = null;
        history = null;
        hasHistory = null;
        clearHistory = null;
        ResetRecall();
        Dismissed?.Invoke();
    }

    public Task HandleAsync(KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Dismiss();
        }
        else if (input.IsFocused && e.KeyModifiers == KeyModifiers.None &&
            (e.Key == Key.Up && Recall(1) || e.Key == Key.Down && historyIndex >= 0 && Recall(-1)))
        {
            e.Handled = true;
        }
        else if (e.Key == Key.Down && input.IsFocused && suggestions.ItemCount > 0)
        {
            e.Handled = true;
            suggestions.SelectedIndex = 0;
            if (suggestions.ContainerFromIndex(0) is ListBoxItem item) item.Focus();
            else suggestions.Focus();
        }
        else if (e.Key == Key.Tab && e.KeyModifiers == KeyModifiers.None &&
            input.IsFocused && suggestions.ItemCount > 0)
        {
            e.Handled = true;
            if (suggestions.SelectedIndex < 0) suggestions.SelectedIndex = 0;
            AcceptSuggestion();
        }
        else if (e.Key == Key.Enter && input.IsFocused)
        {
            e.Handled = true;
            Preview();
        }
        else if (e.Key == Key.Enter && suggestions.IsKeyboardFocusWithin)
        {
            e.Handled = true;
            AcceptSuggestion();
        }
        return Task.CompletedTask;
    }

    private void AcceptSuggestion()
    {
        if (suggestions.SelectedItem is string command) AcceptSuggestion(command);
    }

    private void AcceptSuggestion(string command)
    {
        if (running) return;
        ResetRecall();
        input.Text = command;
        input.CaretIndex = command.Length;
        input.Focus();
    }

    private void UpdateInput()
    {
        var text = input.Text ?? "";
        if (text != recalledText) ResetRecall();
        prepared = null;
        Say(string.IsNullOrWhiteSpace(text) ? Hint : "");
        previewButton.IsEnabled = !running && !string.IsNullOrWhiteSpace(text);
        executeButton.IsEnabled = false;
        clearHistoryButton.IsEnabled = !running && hasHistory?.Invoke() == true;
        RefreshSuggestions();
    }

    private void Say(string text)
    {
        // Shown before the text is set, so that a screen reader hears the live region change.
        // Hidden when empty, so that no blank line stands above the suggestions.
        output.IsVisible = text.Length > 0;
        output.Text = text;
        // The line is above the suggestions, which the person can have scrolled.
        if (text.Length > 0) results.Offset = default;
    }

    private void RefreshSuggestions()
    {
        var text = input.Text ?? "";
        var matches = suggest?.Invoke(text).Where(command => command != text).Take(8).ToArray();
        suggestions.ItemsSource = matches;
        suggestions.IsVisible = matches is { Length: > 0 };
    }

    public void RefreshScope(string reason)
    {
        activity.Clear();
        scopeRevision++;
        ResetRecall();
        prepared = null;
        executeButton.IsEnabled = false;
        Say(reason);
        RefreshSuggestions();
    }

    // Contributed commands can change while the panel is open.
    public void RefreshCommands()
    {
        if (IsVisible && !running) RefreshSuggestions();
    }

    private bool Recall(int direction)
    {
        if (history?.Invoke() is not { Count: > 0 } entries) return false;
        if (historyIndex < 0) draft = input.Text ?? "";
        historyIndex = Math.Clamp(historyIndex + direction, -1, entries.Count - 1);
        recalledText = historyIndex >= 0 ? entries[historyIndex] : draft;
        input.Text = recalledText;
        input.CaretIndex = recalledText.Length;
        prepared = null;
        executeButton.IsEnabled = false;
        return true;
    }

    private void ResetRecall()
    {
        historyIndex = -1;
        recalledText = null;
        draft = "";
    }

    private void Preview()
    {
        if (!previewButton.IsEnabled || preview is null || input.Text is not { } text) return;
        prepared = null;
        executeButton.IsEnabled = false;
        try
        {
            Say(preview(text));
            prepared = text;
            executeButton.IsEnabled = true;
        }
        catch (Exception exception)
        {
            Say(exception.Message);
        }
    }

    private async Task ExecuteAsync()
    {
        if (!IsVisible || running || prepared is not { } command || command != input.Text || execute is null) return;
        var revision = scopeRevision;
        running = true;
        prepared = null;
        if (executeButton.IsFocused) input.Focus();
        input.IsReadOnly = true;
        suggestions.IsEnabled = previewButton.IsEnabled = executeButton.IsEnabled =
            clearHistoryButton.IsEnabled = false;
        using var working = OperationButtonState.Begin(executeButton, "Running…");
        try
        {
            var execution = execute(command);
            if (!execution.IsCompleted && revision == scopeRevision) Say("Executing…");
            using var pending = execution.IsCompleted || revision != scopeRevision
                ? null : activity.Begin($"Executing · {scopeLabel.Text}");
            PublishResult(await execution, revision);
        }
        catch (Exception exception)
        {
            PublishResult(CommandOutcome.Refused(exception.Message), revision);
        }
        finally
        {
            running = false;
            input.IsReadOnly = false;
            suggestions.IsEnabled = true;
            previewButton.IsEnabled = !string.IsNullOrWhiteSpace(input.Text);
            clearHistoryButton.IsEnabled = hasHistory?.Invoke() == true;
            ResetRecall();
            RefreshSuggestions();
        }
    }

    private void PublishResult(CommandOutcome result, long revision)
    {
        if (!IsVisible || revision != scopeRevision) return;
        Say(result.Message);
        Executed?.Invoke(result);
    }
}
