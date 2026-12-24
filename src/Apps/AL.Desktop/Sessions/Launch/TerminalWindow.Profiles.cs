using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    private string? defaultShell;

    private async Task ChooseDefaultShellAsync()
    {
        if (closing) return;
        var profiles = new ShellProfileChoices(OfferedShells, defaultShell);

        var choices = new ComboBox
        {
            Name = "DefaultShellChoices",
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        AutomationProperties.SetName(choices, "Default shell");
        choices.Items.Add(profiles.Automatic is { } automatic ? $"Automatic ({ShellChoiceName(automatic)})" : "Automatic");
        foreach (var profile in profiles.Profiles)
        {
            var name = ShellChoiceName(profile.Id);
            choices.Items.Add(profile.Available ? name : $"{name} (unavailable)");
        }
        choices.SelectedIndex = profiles.SelectedIndex;

        var cancel = ActionButton("Cancel");
        cancel.Name = "CancelDefaultShell";
        cancel.IsCancel = true;
        var apply = ActionButton("Apply", WorkspaceButtonVariant.Primary);
        apply.Name = "ApplyDefaultShell";
        apply.IsDefault = true;
        var dialog = new Window
        {
            Title = "Default shell for this window",
            Width = 350,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            RequestedThemeVariant = RequestedThemeVariant,
            Background = Surface,
            Content = new StackPanel
            {
                Margin = new Thickness(16), Spacing = 12,
                Children =
                {
                    choices,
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
        void CheckSelection() => apply.IsEnabled = profiles.TryResolve(choices.SelectedIndex, OfferedShells, out _);
        CheckSelection();
        choices.SelectionChanged += (_, _) => CheckSelection();
        cancel.Click += (_, _) => CloseAlDialog(dialog, false);
        apply.Click += (_, _) => { if (apply.IsEnabled) CloseAlDialog(dialog, true); };
        if (!await ShowAlDialogAsync<bool>(dialog, () => choices.Focus()) || closing) return;
        if (!profiles.TryResolve(choices.SelectedIndex, OfferedShells, out var chosen))
        {
            Notify("The selected shell is no longer available. Choose a default shell again.", NoticeSeverity.Warning);
            return;
        }
        if (CommitDesktopPreferences(current => current with { Shell = chosen }) is { } committed)
        {
            defaultShell = committed.Shell;
            Notify(defaultShell is null
                ? "Default shell set to Automatic."
                : $"Default shell set to {ShellChoiceName(defaultShell)}.", NoticeSeverity.Success);
        }
    }
}
