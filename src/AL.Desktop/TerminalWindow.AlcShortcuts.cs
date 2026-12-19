using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
    // Offer only chords unassigned to the other workspace actions.
    private static readonly Key?[] ConfigurableKeys = DesktopPreferences.ShortcutKeys.ToArray();
    private const KeyModifiers ShortcutModifiers = KeyModifiers.Control | KeyModifiers.Shift;
    private Key? alcShortcut = Key.Space;
    private Key? paletteShortcut = Key.P;

    private string AlcShortcutText => ShortcutText(alcShortcut);
    private string PaletteShortcutText => ShortcutText(paletteShortcut);

    private bool IsAlcShortcut(KeyEventArgs e) => MatchesShortcut(alcShortcut, e);
    private bool IsPaletteShortcut(KeyEventArgs e) => MatchesShortcut(paletteShortcut, e);

    private static bool MatchesShortcut(Key? key, KeyEventArgs e) =>
        key == e.Key && e.KeyModifiers == ShortcutModifiers;

    private static string ShortcutText(Key? key) => key is null ? "Disabled" : $"Ctrl+Shift+{key}";

    private async Task ChooseAlcShortcutsAsync()
    {
        var alc = ShortcutChoices("AlcShortcutChoices", "AL commands shortcut", alcShortcut);
        var paletteChoice = ShortcutChoices("PaletteShortcutChoices", "Command palette shortcut", paletteShortcut);
        var warning = Label("Choose different shortcuts.", 12, Text);
        warning.IsVisible = false;
        AutomationProperties.SetLiveSetting(warning, AutomationLiveSetting.Polite);
        var cancel = ActionButton("Cancel");
        cancel.IsCancel = true;
        var apply = ActionButton("Apply");
        apply.Name = "ApplyAlcShortcuts";
        apply.IsDefault = true;
        var dialog = new Window
        {
            Title = "Command shortcuts for this window",
            Width = 350,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            ShowInTaskbar = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            RequestedThemeVariant = RequestedThemeVariant,
            Background = Surface,
            Content = new StackPanel
            {
                Margin = new Thickness(16), Spacing = 8,
                Children =
                {
                    Label("AL commands", 13, Text), alc,
                    Label("Command palette", 13, Text), paletteChoice,
                    warning,
                    new StackPanel
                    {
                        Orientation = Orientation.Horizontal,
                        HorizontalAlignment = HorizontalAlignment.Right,
                        Spacing = 8,
                        Children = { cancel, apply }
                    }
                }
            }
        };
        void CheckSelection()
        {
            var alcIndex = alc.SelectedIndex;
            var paletteIndex = paletteChoice.SelectedIndex;
            warning.IsVisible = alcIndex >= 0 && alcIndex == paletteIndex && ConfigurableKeys[alcIndex] is not null;
            apply.IsEnabled = alcIndex >= 0 && paletteIndex >= 0 && !warning.IsVisible;
        }
        alc.SelectionChanged += (_, _) => CheckSelection();
        paletteChoice.SelectionChanged += (_, _) => CheckSelection();
        cancel.Click += (_, _) => dialog.Close(false);
        apply.Click += (_, _) => { if (apply.IsEnabled) dialog.Close(true); };
        dialog.Opened += (_, _) => alc.Focus();
        if (await dialog.ShowDialog<bool>(this))
        {
            var commandKey = ConfigurableKeys[alc.SelectedIndex];
            var paletteKey = ConfigurableKeys[paletteChoice.SelectedIndex];
            if (SaveDesktopPreferences(current => current with { CommandsShortcut = commandKey, PaletteShortcut = paletteKey }))
            {
                alcShortcut = commandKey;
                paletteShortcut = paletteKey;
            }
        }
        ActiveTerminal.Focus();
    }

    private static ComboBox ShortcutChoices(string name, string label, Key? selected)
    {
        var choices = new ComboBox
        {
            Name = name,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = ConfigurableKeys.Select(ShortcutText).ToArray(),
            SelectedIndex = Array.IndexOf(ConfigurableKeys, selected)
        };
        AutomationProperties.SetName(choices, label);
        return choices;
    }
}
