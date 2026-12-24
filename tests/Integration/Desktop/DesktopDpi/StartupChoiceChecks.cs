using AL.Desktop;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

internal static class StartupChoiceChecks
{
    internal static void Run()
    {
        CheckFailedSave();
        CheckSettingsPage();
    }

    private static void CheckFailedSave()
    {
        var fail = true;
        var saved = new List<bool>();
        var view = new StartupChoiceView(Brushes.White, () => true, reopen =>
        {
            if (fail) throw new UnauthorizedAccessException();
            saved.Add(reopen);
        });
        var window = new Window { Width = 400, Height = 200, Content = view };
        window.Show();
        try
        {
            var reopenLast = Find<RadioButton>(window, "StartupReopenLast");
            var showHome = Find<RadioButton>(window, "StartupShowHome");
            var problem = Find<TextBlock>(window, "StartupChoiceProblem");
            Check(reopenLast.IsChecked == true && !problem.IsVisible, "the saved choice is selected without a problem");
            Select(window, showHome);
            Check(reopenLast.IsChecked == true && showHome.IsChecked == false && problem.IsVisible &&
                problem.Text == "Could not save your startup choice.", "a failed save selects the earlier choice and says so");
            fail = false;
            Select(window, showHome);
            Check(showHome.IsChecked == true && reopenLast.IsChecked == false && !problem.IsVisible &&
                saved.SequenceEqual([false]), "a later save succeeds once and clears the problem");
        }
        finally { window.Close(); }
    }

    private static void CheckSettingsPage()
    {
        // The choice is a marker file: it must be the one of this test instance, never the one of the person.
        var instance = Guid.Parse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE")!).ToString("N");
        var marker = WorkspaceStorage.StartupMarker();
        Check(marker == Path.Combine(Path.GetTempPath(), "AL-workspace-tests", instance, "start-empty"),
            "the startup marker is in the test data folder: " + marker);
        Check(TerminalWindow.StartupEnabled, "AL reopens the last session by default");
        var window = new TerminalWindow(true) { Width = 900, Height = 640 };
        window.Show();
        try
        {
            Dispatcher.UIThread.RunJobs();
            var open = (Task)typeof(TerminalWindow).GetMethod("OpenSettingsAsync",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(window, null)!;
            open.GetAwaiter().GetResult();
            Dispatcher.UIThread.RunJobs();
            var settings = window.GetVisualDescendants().OfType<SettingsView>().Single();
            settings.NavigateTo(new("sessions", "sessions.startup"));
            Dispatcher.UIThread.RunJobs();
            var reopenLast = Find<RadioButton>(window, "StartupReopenLast");
            var showHome = Find<RadioButton>(window, "StartupShowHome");
            Check(showHome.IsEffectivelyVisible && reopenLast.IsFocused && reopenLast.IsChecked == true &&
                window.GetVisualDescendants().OfType<TextBlock>()
                    .Any(label => label.Text == "When AL starts" && label.IsEffectivelyVisible),
                "Sessions & startup shows the group and search targets its selected choice");

            Select(window, showHome);
            Check(!TerminalWindow.StartupEnabled && File.Exists(marker), "Show Home is saved at once");
            Check(!settings.HasPendingChanges, "the startup choice waits for no Apply");

            settings.NavigateTo(new("keyboard"));
            TerminalWindow.SetStartup(true);
            settings.NavigateTo(new("sessions"));
            Dispatcher.UIThread.RunJobs();
            Check(reopenLast.IsChecked == true, "opening the page shows the choice saved elsewhere");
            Select(window, showHome);
            Check(!TerminalWindow.StartupEnabled, "Show Home can be selected again");
            Select(window, reopenLast);
            Check(TerminalWindow.StartupEnabled && !File.Exists(marker), "Reopen the last session is saved at once");
            Console.WriteLine("PASS startup choice in Settings, saved at once in " + marker);
        }
        finally
        {
            window.Close();
            TerminalWindow.SetStartup(true);
        }
    }

    private static void Select(Window window, RadioButton choice)
    {
        choice.Focus();
        window.KeyPress(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
        window.KeyRelease(Key.Space, RawInputModifiers.None, PhysicalKey.Space, " ");
        Dispatcher.UIThread.RunJobs();
    }

    private static T Find<T>(Window window, string name) where T : Control =>
        window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException("Startup choice: " + message);
    }
}
