using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

namespace AL.Desktop;

/// <summary>What AL does when it starts. A choice is saved as soon as it is selected.</summary>
internal sealed class StartupChoiceView : StackPanel
{
    private readonly RadioButton reopenLast = new() { Name = "StartupReopenLast", Content = "Reopen the last session" };
    private readonly RadioButton showHome = new() { Name = "StartupShowHome", Content = "Show Home" };
    private readonly Func<bool> reopensLast;
    private readonly Action<bool> save;
    private readonly Action<string> reportFailure;
    private bool showing;

    internal StartupChoiceView(IBrush text, Func<bool> reopensLast, Action<bool> save, Action<string> reportFailure)
    {
        this.reopensLast = reopensLast;
        this.save = save;
        this.reportFailure = reportFailure;
        foreach (var choice in new[] { reopenLast, showHome })
        {
            choice.Foreground = text;
            AutomationProperties.SetName(choice, (string)choice.Content!);
            // PropertyChanged comes after the group has cleared the other button, so a failed save can select it again.
            choice.PropertyChanged += OnChoiceChanged;
            Children.Add(choice);
        }
        Reload();
    }

    internal RadioButton Selected => showHome.IsChecked == true ? showHome : reopenLast;

    /// <summary>Shows the saved choice again. Another window can have changed it.</summary>
    internal void Reload()
    {
        try
        {
            Show(reopensLast());
            IsEnabled = true;
        }
        catch (Exception e) when (IsStorageFailure(e)) { IsEnabled = false; }
    }

    private void Show(bool reopen)
    {
        showing = true;
        (reopen ? reopenLast : showHome).IsChecked = true;
        showing = false;
    }

    private void OnChoiceChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (showing || e.Property != ToggleButton.IsCheckedProperty || sender is not RadioButton { IsChecked: true }) return;
        var reopen = ReferenceEquals(sender, reopenLast);
        try
        {
            save(reopen);
        }
        catch (Exception exception) when (IsStorageFailure(exception))
        {
            Show(!reopen);
            reportFailure("Could not save your startup choice.");
        }
    }

    private static bool IsStorageFailure(Exception e) =>
        e is IOException or UnauthorizedAccessException or ArgumentException;
}
