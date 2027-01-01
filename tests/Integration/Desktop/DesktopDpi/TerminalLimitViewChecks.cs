using AL.Desktop;
using AL.Session.Contracts;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

/// <summary>The three limit choices where a person makes them, also removing a limit again.</summary>
internal static class TerminalLimitViewChecks
{
    internal static void Run()
    {
        CheckRunningTerminal();
        CheckDefaults();
        CheckProject();
        Console.WriteLine("PASS no limit, economical and custom in Settings, on a running terminal and for a project");
    }

    private static TerminalResourceSnapshot Reading(TerminalJobLimits limits)
    {
        static ResourceReading<T> Read<T>(T? value) where T : struct => value is { } known
            ? ResourceReading<T>.Known(known) : new(ResourceReadingState.Unconfigured, null);
        return TerminalResourceSnapshot.Unsupported with
        {
            LocalCpuBasisPoints = Read(limits.CpuBasisPoints), LocalMemoryBytes = Read(limits.MemoryBytes),
            LocalProcesses = Read(limits.Processes)
        };
    }

    private static void CheckRunningTerminal()
    {
        var view = new ResourceDisplay("Test", Brushes.White, Brushes.Gray, Brushes.Blue, Brushes.Gray);
        var applied = new List<TerminalJobLimits>();
        view.ApplyLimit += (_, limits) => applied.Add(limits);
        var window = new Window { Width = 500, Height = 800, Content = new ScrollViewer { Content = view } };
        try
        {
            window.Show();
            var session = new SessionInfo(Guid.NewGuid(), "cmd", 1, 1, 1, true, false);
            var target = new ResourceTarget(Guid.NewGuid(), null, session.Id, 1, false,
                new SessionTarget(session.Id, 1, 1), 0);
            void Read(TerminalJobLimits limits, ResourceTarget? at = null)
            {
                view.Update(new ResourceViewState(at ?? target, session, "cmd", Reading(limits), null, null, false));
                VisualConsistencyChecks.Flush(window);
            }

            Read(TerminalJobLimits.None);
            T Find<T>(string name) where T : Control =>
                window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);
            var choice = Find<ComboBox>("TestLimitChoice");
            var memory = Find<TextBox>("TestMemoryLimit");
            var apply = Find<Button>("TestApplyCpu");
            void Apply()
            {
                Require(apply.IsEffectivelyEnabled, "a change can be applied");
                apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            }

            Require(choice.SelectedIndex == 0 && !memory.IsEffectivelyVisible && !apply.IsEffectivelyEnabled,
                "a terminal without limits says so and has nothing to apply");
            choice.SelectedIndex = 1;
            Apply();
            Require(applied[^1] == TerminalJobLimits.Economical, "economical limits are asked for");
            Read(TerminalJobLimits.Economical);
            Require(choice.SelectedIndex == 1 && !apply.IsEnabled, "the choice follows the reading");
            choice.SelectedIndex = 0;
            Apply();
            Require(applied[^1] == TerminalJobLimits.None, "removing the limits is asked for");
            Read(TerminalJobLimits.None);

            choice.SelectedIndex = 2;
            Require(memory.IsEffectivelyVisible && !apply.IsEnabled, "custom shows its fields and changes nothing yet");
            memory.Text = "2";
            Apply();
            Require(applied[^1] == new TerminalJobLimits(null, 2UL << 30, null), "one limit of one's own");
            memory.Text = "lots";
            Require(!apply.IsEnabled && window.GetVisualDescendants().OfType<TextBlock>()
                .Any(text => text.IsEffectivelyVisible && text.Text?.StartsWith("Enter a number from 0.0625") == true),
                "a value that cannot be read is refused in words");
            Read(TerminalJobLimits.None);
            Require(memory.Text == "lots", "a newer reading keeps what the person types");
            Read(TerminalJobLimits.None, target with { Revision = 1 });
            Require(memory.Text == "" && choice.SelectedIndex == 0, "another selection drops the draft");

            Read(TerminalJobLimits.Economical, target with { Writer = null });
            Require(choice.SelectedIndex == 1 && !choice.IsEnabled && !apply.IsEnabled,
                "read-only shows and changes nothing");
        }
        finally { window.Close(); }
    }

    private static void CheckDefaults()
    {
        var store = DesktopPreferencesStore.Open();
        var original = store.Read().Preferences;
        store.Update(_ => DesktopPreferences.Default);
        try
        {
            using var page = new SettingsPageDriver(new TerminalWindow(diagnostic: true));
            page.Open("sessions");
            var choice = page.Find<ComboBox>("DefaultTerminalLimits");
            var memory = page.Find<TextBox>("DefaultTerminalMemory");
            Require(choice.SelectedIndex == 0 && !memory.IsEffectivelyVisible, "a new user has no limit");
            page.Select("DefaultTerminalLimits", 2);
            page.Type("DefaultTerminalMemory", "1.5");
            Require(store.Read().Preferences.DefaultLimits == new TerminalJobLimits(null, 1536UL << 20, null),
                "the memory limit is saved");
            page.Type("DefaultTerminalProcesses", "0");
            Require(store.Read().Preferences.DefaultLimits.Processes is null &&
                page.Find<TextBlock>("DefaultTerminalProcessesReason").IsEffectivelyVisible, "no processes is refused");
            page.Type("DefaultTerminalProcesses", "32");
            Require(store.Read().Preferences.DefaultLimits.Processes == 32, "the process limit is saved");
            memory.BringIntoView();
            page.Flush();
            VisualConsistencyChecks.Capture(page.Window, TerminalTheme.Carbon, 1, "settings-limits");
            page.Select("DefaultTerminalLimits", 0);
            Require(store.Read().Preferences.DefaultLimits == TerminalJobLimits.None && !memory.IsEffectivelyVisible,
                "No limit removes all of them");
        }
        finally { store.Update(_ => original); }
    }

    private static void CheckProject()
    {
        var field = new TextBox { Text = "" };
        var choice = CpuShareChoice.For(field, "Choice", "CPU budget");
        Require(choice.SelectedIndex == 0, "no value is the same as Settings");
        choice.SelectedIndex = 1;
        Require(field.Text == "5", "Economical fills the field");
        field.Text = "7,5";
        Require(choice.SelectedIndex == 2, "another value is custom");
        choice.SelectedIndex = 0;
        Require(field.Text == "", "Same as Settings empties the field");

        var window = new TerminalWindow(diagnostic: true) { Width = 900, Height = 720 };
        try
        {
            window.Show();
            VisualConsistencyChecks.Flush(window);
            var asked = ProjectCpuDialog.ShowAsync(window.Dialogs, 750, null, Brushes.Black, Brushes.White, Brushes.Gray,
                Brushes.Gray);
            VisualConsistencyChecks.Flush(window);
            T Find<T>(string name) where T : Control =>
                window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);
            var shown = Find<ComboBox>("ProjectCpuChoice");
            var percent = Find<TextBox>("ProjectCpuPercent");
            Require(shown.SelectedIndex == 2 && percent.IsEffectivelyVisible, "a value of its own is shown");
            shown.SelectedIndex = 1;
            Require(!percent.IsEffectivelyVisible, "only Custom asks for a number");
            Find<Button>("ProjectCpuSave").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            Require(asked.IsCompleted && asked.Result == new ProjectCpuLimit(500), "Economical is saved as 5 %");
        }
        finally { window.Close(); }
    }

    private static void Require(bool success, string reason)
    {
        if (!success) throw new InvalidOperationException("Terminal limits: " + reason);
    }
}
