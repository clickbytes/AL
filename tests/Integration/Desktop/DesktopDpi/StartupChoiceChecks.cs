using AL.Desktop;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

internal static class StartupChoiceChecks
{
    internal static void Run()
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
            CheckFailedSave(window, marker, reopenLast, showHome);
            Console.WriteLine("PASS startup choice in Settings, saved at once in " + marker);
        }
        finally
        {
            window.Close();
            TerminalWindow.SetStartup(true);
        }
    }

    // A folder where the marker file belongs makes the real save fail.
    private static void CheckFailedSave(TerminalWindow window, string marker, RadioButton reopenLast,
        RadioButton showHome)
    {
        var earlier = window.Notices.History.Count;
        Directory.CreateDirectory(marker);
        try
        {
            Select(window, showHome);
            Check(reopenLast.IsChecked == true && showHome.IsChecked == false,
                "a failed save selects the earlier choice");
            Check(window.Notices.History.Count == earlier + 1 &&
                window.Notices.History[0] is
                    { Text: "Could not save your startup choice.", Severity: NoticeSeverity.Failure } notice &&
                window.Notices.Current == notice, "a failed save is a failure notice of the window");
        }
        finally { Directory.Delete(marker); }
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
