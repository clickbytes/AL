using System.Reflection;
using AL.Desktop;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

/// <summary>The settings of the shared shell list, rendered in a dark and a light theme.</summary>
internal static class ShellSettingsChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    internal static void Run()
    {
        var store = DesktopPreferencesStore.Open();
        var original = store.Read().Preferences;
        try
        {
            foreach (var theme in new[] { TerminalTheme.Carbon, TerminalTheme.All.Single(item => item.Name == "Paper") })
                Check(store, theme);
        }
        finally
        {
            store.Update(current => current with { LoadShellProfile = original.LoadShellProfile, CustomShell = original.CustomShell });
        }
        Console.WriteLine("PASS startup file option and custom shell settings in a dark and a light theme");
    }

    private static void Check(DesktopPreferencesStore store, TerminalTheme theme)
    {
        store.Update(current => current with { LoadShellProfile = false, CustomShell = null });
        var window = new TerminalWindow(diagnostic: true) { Width = 900, Height = 720 };
        try
        {
            window.Show();
            VisualConsistencyChecks.SetTheme(window, theme);
            var controller = typeof(TerminalWindow).GetField("controller", Members)!.GetValue(window)!;
            controller.GetType().GetProperty("Shells", Members)!.SetValue(controller,
                new[] { "pwsh", "cmd", "git-bash", "wsl" });
            ((Task)typeof(TerminalWindow).GetMethod("OpenSettingsAsync", Members)!.Invoke(window, null)!).GetAwaiter().GetResult();
            VisualConsistencyChecks.Flush(window);
            var view = window.GetVisualDescendants().OfType<SettingsView>().Single();
            view.NavigateTo(new("sessions", "sessions.shellProfile"));
            VisualConsistencyChecks.Flush(window);
            T Find<T>(string name) where T : Control =>
                window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);
            void Click(Button button)
            {
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                VisualConsistencyChecks.Flush(window);
            }

            var option = Find<CheckBox>("LoadShellProfile");
            Require(option.IsChecked == false && option.IsEffectivelyVisible, "the option is off by default");
            option.IsChecked = true;
            Click(option);
            Require(!store.Read().Preferences.LoadShellProfile, "the option waits for Apply");
            Click(Find<Button>("ApplySettings"));
            Require(store.Read().Preferences.LoadShellProfile, "Apply saves the option");

            Click(Find<Button>("SettingsCustomShell"));
            Find<TextBox>("CustomShellPath").Text = "myshell.cmd";
            Click(Find<Button>("SaveCustomShell"));
            Require(Find<TextBlock>("CustomShellStatus").Text!.Contains("native executable"), "a wrapper is refused");
            Find<TextBox>("CustomShellPath").Text = Environment.ProcessPath;
            Find<TextBox>("CustomShellArguments").Text = "--login\ntwo words";
            VisualConsistencyChecks.Capture(window, theme, 1, "custom-shell");
            Click(Find<Button>("SaveCustomShell"));
            var saved = store.Read().Preferences.CustomShell;
            Require(saved is not null && saved.ExecutablePath == Environment.ProcessPath &&
                saved.Arguments.SequenceEqual(["--login", "two words"]), "the custom shell is saved");
            Require(Find<TextBlock>("SettingsCustomShellValue").Text == Environment.ProcessPath, "the setting shows the file");

            // The window is not connected, so the host that lacks the option is shown directly.
            var presenter = (SettingsPresenter)typeof(TerminalWindow).GetField("settings", Members)!.GetValue(window)!;
            view.Render(presenter.Present(theme, null, null, "Alt+P", "Ctrl+P", ["cmd"], userProfileSupported: false));
            VisualConsistencyChecks.Flush(window);
            Require(Find<TextBlock>("ShellProfileUnsupported").IsEffectivelyVisible, "an older host is named");
            Find<CheckBox>("LoadShellProfile").BringIntoView();
            VisualConsistencyChecks.Flush(window);
            VisualConsistencyChecks.Capture(window, theme, 1, "shell-settings");
            VisualConsistencyChecks.ExpectFieldSizes(view, "session settings");
            view.NavigateTo(new("terminal", "terminal.textSize"));
            VisualConsistencyChecks.Flush(window);
            VisualConsistencyChecks.ExpectFieldSizes(view, "terminal settings");
            VisualConsistencyChecks.Capture(window, theme, 1, "terminal-settings");
            view.NavigateTo(new("sessions", "sessions.shellProfile"));
            VisualConsistencyChecks.Flush(window);

            var choose = (Task)typeof(TerminalWindow).GetMethod("ChooseDefaultShellAsync", Members)!.Invoke(window, null)!;
            VisualConsistencyChecks.Flush(window);
            var choices = Find<ComboBox>("DefaultShellChoices");
            var file = saved!.FileName;
            Require(choices.Items.OfType<string>().SequenceEqual(
                ["Automatic (PowerShell 7)", "PowerShell 7", "Command Prompt", "Git Bash", "WSL", file]),
                "the custom shell is a choice under its file name");
            choices.SelectedIndex = choices.ItemCount - 1;
            VisualConsistencyChecks.Capture(window, theme, 1, "default-shell");
            Click(Find<Button>("CancelDefaultShell"));
            Require(choose.IsCompletedSuccessfully, "the default shell dialog closes");

            Click(Find<Button>("SettingsCustomShell"));
            Click(Find<Button>("RemoveCustomShell"));
            Require(store.Read().Preferences.CustomShell is null, "the custom shell is removed");
        }
        finally { window.Close(); }
    }

    private static void Require(bool success, string reason)
    {
        if (!success) throw new InvalidOperationException(reason);
    }
}
