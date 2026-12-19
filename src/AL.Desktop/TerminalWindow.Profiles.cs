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
        var available = controller.Shells.ToArray();
        var profiles = new List<string?> { null };
        profiles.AddRange(available);
        if (defaultShell is not null && !available.Contains(defaultShell))
            profiles.Add(defaultShell);

        var choices = new ComboBox
        {
            Name = "DefaultShellChoices",
            HorizontalAlignment = HorizontalAlignment.Stretch
        };
        AutomationProperties.SetName(choices, "Default shell");
        var automaticShell = WorkspaceTabs.Preferred(available);
        choices.Items.Add(automaticShell is null ? "Automatic" : $"Automatic ({ShellName(automaticShell)})");
        foreach (var profile in profiles.Skip(1))
        {
            var name = ShellName(profile!);
            choices.Items.Add(available.Contains(profile) ? name : $"{name} (unavailable)");
        }
        choices.SelectedIndex = profiles.IndexOf(defaultShell);

        var cancel = ActionButton("Cancel");
        cancel.Name = "CancelDefaultShell";
        cancel.IsCancel = true;
        var apply = ActionButton("Apply");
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
        choices.SelectionChanged += (_, _) =>
            apply.IsEnabled = choices.SelectedIndex >= 0 &&
                (choices.SelectedIndex == 0 || available.Contains(profiles[choices.SelectedIndex]));
        if (defaultShell is not null && !available.Contains(defaultShell)) apply.IsEnabled = false;
        dialog.Opened += (_, _) => choices.Focus();
        cancel.Click += (_, _) => dialog.Close(false);
        apply.Click += (_, _) => dialog.Close(true);
        if (await dialog.ShowDialog<bool>(this) && choices.SelectedIndex >= 0)
        {
            var chosen = profiles[choices.SelectedIndex];
            if (SaveDesktopPreferences(current => current with { Shell = chosen }))
            {
                defaultShell = chosen;
                controller.SetMessage(defaultShell is null
                    ? "Default shell set to Automatic."
                    : $"Default shell set to {ShellName(defaultShell)}.");
            }
        }
        ActiveTerminal.Focus();
    }
}
