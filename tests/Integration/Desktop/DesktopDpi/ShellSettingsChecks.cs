using System.Reflection;
using AL.Desktop;
using AL.Discovery;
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
        var folder = Directory.CreateTempSubdirectory("al-per-user-git-");
        var passed = false;
        try
        {
            foreach (var theme in new[] { TerminalTheme.Carbon, TerminalTheme.All.Single(item => item.Name == "Paper") })
            {
                Check(store, theme);
                CheckPerUserGitBash(store, theme, folder.FullName);
            }
            passed = true;
        }
        finally
        {
            store.Update(current => current with { LoadShellProfile = original.LoadShellProfile, CustomShell = original.CustomShell });
            if (passed) folder.Delete(true);
            else Console.WriteLine($"Test data kept in {folder.FullName}");
        }
        Console.WriteLine("PASS startup file option and custom shell settings in a dark and a light theme");
        Console.WriteLine("PASS a per-user Git Bash is only offered as a custom shell that asks for approval");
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

    // A stand-in installation under its own folder. The file is only ever looked at.
    private static void CheckPerUserGitBash(DesktopPreferencesStore store, TerminalTheme theme, string folder)
    {
        store.Update(current => current with { CustomShell = new(Environment.ProcessPath!, ["--login"]) });
        var file = Path.Combine(folder, @"Programs\Git\bin\bash.exe");
        Require(new PerUserGitBash(folder, File.Exists).Find() is null || File.Exists(file), "no file, no offer");
        Require(new PerUserGitBash("", _ => true).Find() is null, "an unknown location offers nothing");
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.Copy(Environment.ProcessPath!, file, overwrite: true);
        var window = new TerminalWindow(diagnostic: true) { Width = 900, Height = 720 };
        try
        {
            window.PerUserShell = new(folder, File.Exists);
            window.Show();
            VisualConsistencyChecks.SetTheme(window, theme);
            ((Task)typeof(TerminalWindow).GetMethod("OpenSettingsAsync", Members)!.Invoke(window, null)!).GetAwaiter().GetResult();
            VisualConsistencyChecks.Flush(window);
            window.GetVisualDescendants().OfType<SettingsView>().Single().NavigateTo(new("sessions", "sessions.customShell"));
            VisualConsistencyChecks.Flush(window);
            T Find<T>(string name) where T : Control =>
                window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);
            void Click(string name)
            {
                Find<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                VisualConsistencyChecks.Flush(window);
            }

            var hint = Find<StackPanel>("PerUserGitBash");
            Require(hint.IsEffectivelyVisible, "the per-user installation is named");
            hint.BringIntoView();
            VisualConsistencyChecks.Flush(window);
            VisualConsistencyChecks.Capture(window, theme, 1, "per-user-git-bash");
            Click("SettingsUsePerUserGitBash");
            Require(Find<TextBox>("CustomShellPath").Text == file && Find<TextBox>("CustomShellArguments").Text is null or "",
                "the custom shell choice is filled with the file");
            Click("CancelCustomShell");
            Require(store.Read().Preferences.CustomShell!.ExecutablePath == Environment.ProcessPath, "Cancel saves nothing");
            Click("SettingsUsePerUserGitBash");
            Click("SaveCustomShell");
            var saved = store.Read().Preferences.CustomShell!;
            Require(saved.ExecutablePath == file && saved.Arguments.Length == 0, "Save sets the custom shell");
            Require(!hint.IsVisible, "the hint leaves once the file is the custom shell");

            // Saving approves nothing: the first start still asks, and a refusal starts nothing.
            var reviews = new List<CliApprovalChange>();
            var approvals = new RememberedApprovals(new CliApprovalStore(Path.Combine(folder, "approvals.json")));
            var start = new CustomShellStart(() => saved, (_, comparison, _, _) =>
            {
                reviews.Add(comparison.Change);
                return Task.FromResult<CliLaunchInput?>(null);
            }, () => approvals);
            var launch = Task.Run(() => start.ApproveAsync(folder, _ => { })).GetAwaiter().GetResult();
            Require(launch is null && reviews is [CliApprovalChange.New], "the file waits for approval");
        }
        finally { window.Close(); }
    }

    private static void Require(bool success, string reason)
    {
        if (!success) throw new InvalidOperationException(reason);
    }
}
