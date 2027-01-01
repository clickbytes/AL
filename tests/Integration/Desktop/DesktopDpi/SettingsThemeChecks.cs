using AL.Desktop;
using AL.Workspaces;
using Avalonia.Controls;
using Avalonia.Threading;

/// <summary>A window can have a theme of its own, also after its state is restored.</summary>
internal static class SettingsThemeChecks
{
    internal static void Run(DesktopPreferencesStore store, Action<Window, double> setScaling)
    {
        CheckOwnTheme(store, setScaling);
        CheckOwnThemeAfterRestart(store);
        Console.WriteLine("PASS a window theme of its own, also after the window state is restored");
    }

    private static void CheckOwnTheme(DesktopPreferencesStore store, Action<Window, double> setScaling)
    {
        using var own = new SettingsPageDriver(new TerminalWindow(diagnostic: true));
        using var follows = new SettingsPageDriver(new TerminalWindow(diagnostic: true));
        own.Open("appearance");
        follows.Open("appearance");
        ChooseOwnTheme(own, "Midnight", capture: true);
        Require(own.Window.Terminal.ColorTheme.Name == "Midnight" && follows.Window.Terminal.ColorTheme.Name == "Carbon" &&
            store.Read().Preferences.Theme == "Carbon", "a theme for this window saves no setting");
        var note = own.Find<TextBlock>("SettingsOwnTheme");
        Require(note.IsEffectivelyVisible && note.Text == "This window uses Midnight. Settings uses Carbon.",
            "the page says which theme the window uses");

        follows.Click("SettingsSwatchPaper");
        Require(own.Window.Terminal.ColorTheme.Name == "Midnight" && follows.Window.Terminal.ColorTheme.Name == "Paper" &&
            note.Text == "This window uses Midnight. Settings uses Paper.", "a window with its own theme keeps it");
        setScaling(own.Window, 1);
        VisualConsistencyChecks.Capture(own.Window, TerminalTheme.All.Single(t => t.Name == "Midnight"), 1,
            "settings-own-theme");

        own.Click("SettingsFollowTheme");
        Require(own.Window.Terminal.ColorTheme.Name == "Paper" && !note.IsEffectivelyVisible,
            "the button returns to the theme from Settings");
        ChooseOwnTheme(own, "Midnight");
        own.Click("SettingsSwatchArctic");
        Require(own.Window.Terminal.ColorTheme.Name == "Arctic" && follows.Window.Terminal.ColorTheme.Name == "Arctic" &&
            !note.IsEffectivelyVisible, "a theme tile drops the window's own theme");
        ChooseOwnTheme(own, "Midnight");
        ChooseOwnTheme(own, null);
        Require(own.Window.Terminal.ColorTheme.Name == "Arctic" && !note.IsEffectivelyVisible,
            "the first row of the list follows Settings");
        store.Update(_ => DesktopPreferences.Default);
    }

    private static void ChooseOwnTheme(SettingsPageDriver page, string? theme, bool capture = false)
    {
        var open = (Task)typeof(TerminalWindow).GetMethod("ChooseTheme", SettingsPageDriver.Members)!.Invoke(page.Window, null)!;
        page.Flush();
        var choices = page.Find<ListBox>("ThemeChoices");
        Require((string)((TextBlock)((ListBoxItem)choices.Items[0]!).Content!).Text! == "Use the theme from Settings",
            "the first row follows Settings");
        choices.SelectedIndex = theme is null ? 0 : TerminalTheme.All.Select(item => item.Name).ToList().IndexOf(theme) + 1;
        page.Flush();
        if (capture) VisualConsistencyChecks.Capture(page.Window, TerminalTheme.Carbon, 1, "theme-dialog");
        page.Click("ApplyTheme");
        SubstituteSessionHost.Wait(open);
        page.Flush();
    }

    private static void CheckOwnThemeAfterRestart(DesktopPreferencesStore store)
    {
        var folder = Directory.CreateTempSubdirectory("al-window-theme-");
        var snapshots = new WorkspaceSnapshotStore(Path.Combine(folder.FullName, "snapshots.db"));
        var saved = new List<WorkspaceSnapshot>();
        var passed = false;
        try
        {
            using (var own = new SettingsPageDriver(new TerminalWindow(diagnostic: true)))
            using (var follows = new SettingsPageDriver(new TerminalWindow(diagnostic: true)))
            {
                own.Open("appearance");
                ChooseOwnTheme(own, "Midnight");
                foreach (var page in new[] { own, follows })
                {
                    AddScreen(page.Window);
                    var captured = (WorkspaceWindowSnapshot)typeof(TerminalWindow)
                        .GetMethod("CaptureMainWindow", SettingsPageDriver.Members)!.Invoke(page.Window, null)!;
                    var snapshot = new WorkspaceSnapshot(new(Guid.NewGuid(), page.Window.Workspace.Id, DateTimeOffset.UtcNow,
                        "Theme", WorkspaceSnapshotKind.Named, WorkspaceSnapshot.CurrentSchemaVersion), [captured]);
                    snapshots.Save(snapshot);
                    saved.Add(snapshot);
                }
            }
            Require(snapshots.Load(saved[0].Info.Id)!.Windows.Single().ThemeId == "Midnight" &&
                snapshots.Load(saved[1].Info.Id)!.Windows.Single().ThemeId is null,
                "only a window with its own theme records one");

            store.Update(current => current with { Theme = "Paper" });
            using var host = new SubstituteSessionHost();
            foreach (var (snapshot, expected) in saved.Zip(new[] { "Midnight", "Paper" }))
            {
                var window = snapshots.Load(snapshot.Info.Id)!.Windows.Single();
                var plans = WorkspaceRestorePlanner.Plan(snapshots.Load(snapshot.Info.Id)!,
                    new HashSet<string> { "cmd", "pwsh", "powershell", "generic" },
                    TerminalTheme.All.Select(t => t.Name).ToHashSet(), null);
                var restored = new TerminalWindow(true, new WorkspaceContext(snapshot.Info.WorkspaceId));
                host.Serve(restored.Controller);
                SubstituteSessionHost.Wait((Task)typeof(TerminalWindow).GetMethod("ShowRestoredMainWindowAsync", SettingsPageDriver.Members)!
                    .Invoke(restored, [window, plans, false, null, false])!);
                try
                {
                    Require(restored.Terminal.ColorTheme.Name == expected, $"restored window uses {expected}");
                }
                finally
                {
                    restored.Close();
                    Dispatcher.UIThread.RunJobs();
                }
            }
            store.Update(_ => DesktopPreferences.Default);
            passed = true;
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (passed) folder.Delete(recursive: true);
            else Console.Error.WriteLine("Window theme files are kept in " + folder.FullName);
        }
    }

    // A screen with one pane that has no terminal, so that the window has something to save.
    private static void AddScreen(TerminalWindow window)
    {
        T Field<T>(string name) => (T)SettingsPageDriver.Value(window, name)!;
        var screen = Guid.NewGuid();
        var pane = new WorkspacePane(Guid.NewGuid(), null);
        if (!WorkspaceLayout.TryRestore(pane, pane.PaneId, out var layout)) throw new InvalidOperationException("Layout.");
        var navigation = Field<WindowNavigationState>("navigation");
        var state = Field<WindowPaneState>("paneState");
        navigation.Tabs.AddRestoredView(screen);
        navigation.RestoredScreen = screen;
        state.Layouts.Add(screen, layout);
        state.Views.Add(pane.PaneId, new Pane(pane, _ => { }, TerminalTheme.Carbon, window.InputScopes,
            ConnectedFixture.Agents));
        navigation.Invalidate();
        typeof(TerminalWindow).GetMethod("Refresh", SettingsPageDriver.Members)!.Invoke(window, null);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Require(bool success, string reason)
    {
        if (!success) throw new InvalidOperationException("Window theme: " + reason);
    }
}
