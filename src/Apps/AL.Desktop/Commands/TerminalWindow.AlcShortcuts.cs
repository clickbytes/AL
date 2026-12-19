using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;

namespace AL.Desktop;

internal sealed partial class TerminalWindow
{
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
        if (closing) return;
        var original = new ShortcutSelection(alcShortcut, paletteShortcut);
        var alc = ShortcutChoices("AlcShortcutChoices", "AL commands shortcut", original.Commands);
        var paletteChoice = ShortcutChoices("PaletteShortcutChoices", "Command palette shortcut", original.Palette);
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
        ShortcutSelection? Selection() => ShortcutSelection.FromIndices(alc.SelectedIndex, paletteChoice.SelectedIndex);
        void CheckSelection()
        {
            var selected = Selection();
            warning.IsVisible = selected is { HasConflict: true };
            apply.IsEnabled = selected is { HasConflict: false };
        }
        CheckSelection();
        alc.SelectionChanged += (_, _) => CheckSelection();
        paletteChoice.SelectionChanged += (_, _) => CheckSelection();
        cancel.Click += (_, _) => CloseAlDialog(dialog, false);
        apply.Click += (_, _) => { if (apply.IsEnabled) CloseAlDialog(dialog, true); };
        if (!await ShowAlDialogAsync<bool>(dialog, () => alc.Focus()) || closing ||
            Selection() is not { HasConflict: false } chosen) return;
        if (CommitDesktopPreferences(current => chosen.ApplyChanges(original, current)) is { } committed)
        {
            alcShortcut = committed.CommandsShortcut;
            paletteShortcut = committed.PaletteShortcut;
        }
    }

    private static ComboBox ShortcutChoices(string name, string label, Key? selected)
    {
        var choices = new ComboBox
        {
            Name = name,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = DesktopPreferences.ShortcutKeys.Select(ShortcutText).ToArray(),
            SelectedIndex = ShortcutSelection.IndexOf(selected)
        };
        AutomationProperties.SetName(choices, label);
        return choices;
    }
}
