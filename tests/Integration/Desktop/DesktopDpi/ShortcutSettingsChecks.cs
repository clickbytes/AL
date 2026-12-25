using AL.Desktop;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

internal static class ShortcutSettingsChecks
{
    internal static void Run()
    {
        var settings = new SettingsView(new(Colors.Black), new(Colors.White), new(Colors.Gray),
            new(Colors.Aqua), new(Colors.Gray), new(Colors.Red), () => true, _ => { }, _ => { });
        var window = new Window { Width = 900, Height = 560, Content = settings };
        window.Show();
        try
        {
            settings.Render(new("Carbon", "Carbon", false, new string('ż', 110), null, default, "Focus left Ctrl+Shift+J"));
            var input = settings.GetVisualDescendants().OfType<TextBox>().Single(b => b.Name == "SettingsSearchQuery");
            var result = settings.GetVisualDescendants().OfType<StackPanel>().Single(panel => panel.Name == "SettingsSearchResults");
            foreach (var (width, query, expected) in new[] { (900, "ctrl+shift+j", true), (340, "focus left", true), (730, "zz-no-match", false) })
            {
                window.Width = width;
                input.Text = query;
                Dispatcher.UIThread.RunJobs();
                window.UpdateLayout();
                if (result.Children.OfType<Button>().Any() != expected)
                    throw new InvalidOperationException($"Settings search results failed at {width} DIP for {query}.");
            }
            input.Text = "ctrl+shift+j";
            Dispatcher.UIThread.RunJobs();
            input.Focus();
            window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "");
            window.KeyRelease(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, "");
            Dispatcher.UIThread.RunJobs();
            if (!settings.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "SettingsShortcuts" && b.IsFocused))
                throw new InvalidOperationException("Keyboard shortcut alias did not route to the Keyboard page.");
        }
        finally { window.Close(); }
        CheckEditor();
        CheckFontDefaults();
    }

    private static void CheckFontDefaults()
    {
        if (!Guid.TryParse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE"), out var instance) || instance == Guid.Empty)
            throw new InvalidOperationException("Font settings test requires isolated preferences.");
        var store = DesktopPreferencesStore.Open();
        var original = store.Read().Preferences.TerminalFontSize;
        var effectiveOriginal = original ?? TerminalMetrics.DefaultFontSize;
        const System.Reflection.BindingFlags members = System.Reflection.BindingFlags.NonPublic |
            System.Reflection.BindingFlags.Instance;
        var window = new TerminalWindow(true);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var inherited = new WorkspacePaneView(new WorkspacePane(Guid.NewGuid(), null), _ => { }, TerminalTheme.Carbon);
        var custom = new WorkspacePaneView(new WorkspacePane(Guid.NewGuid(), null), _ => { }, TerminalTheme.Carbon);
        try
        {
            var state = (WindowPaneState)typeof(TerminalWindow).GetField("paneState", members)!.GetValue(window)!;
            state.Views.Add(inherited.PaneId, inherited);
            state.Views.Add(custom.PaneId, custom);
            custom.SetFontSize(15, isOverride: true);
            var open = (Task)typeof(TerminalWindow).GetMethod("OpenSettingsAsync", members)!.Invoke(window, null)!;
            open.GetAwaiter().GetResult();
            Dispatcher.UIThread.RunJobs();
            window.GetVisualDescendants().OfType<SettingsView>().Single().NavigateTo(new("appearance"));
            void Choose(string name)
            {
                var button = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == name);
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Dispatcher.UIThread.RunJobs();
                if (button.BorderThickness.Left != 2)
                    throw new InvalidOperationException("Font size was not selected: " + name);
            }
            Choose("TerminalFont20");
            if (window.Terminal.TerminalFontSize != 20 || inherited.Terminal.TerminalFontSize != 20 ||
                custom.Terminal.TerminalFontSize != 15 || store.Read().Preferences.TerminalFontSize != 20)
                throw new InvalidOperationException("The size was not saved at once or an explicit override was lost.");
            var reopened = new TerminalWindow(true);
            try
            {
                reopened.Show();
                Dispatcher.UIThread.RunJobs();
                if (reopened.Terminal.TerminalFontSize != 20)
                    throw new InvalidOperationException("New window did not inherit the saved terminal font.");
                Choose("ResetTerminalFont");
                if (store.Read().Preferences.TerminalFontSize is not null ||
                    window.Terminal.TerminalFontSize != TerminalMetrics.DefaultFontSize ||
                    reopened.Terminal.TerminalFontSize != TerminalMetrics.DefaultFontSize ||
                    custom.Terminal.TerminalFontSize != 15)
                    throw new InvalidOperationException("Reset did not reach every open window.");
            }
            finally { reopened.Close(); }
        }
        finally
        {
            window.Close();
            store.Update(current => current with { TerminalFontSize = original });
        }
    }

    private static void CheckEditor()
    {
        var window = new TerminalWindow(true) { Width = 480, Height = 410 };
        window.Show();
        try
        {
            var editor = typeof(TerminalWindow).GetMethod("ChooseAlcShortcutsAsync",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
            var edit = (Task)editor.Invoke(window, null)!;
            Dispatcher.UIThread.RunJobs();
            T Find<T>(string name) where T : Control =>
                window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);
            const string increase = "terminal.text-size:increase", decrease = "terminal.text-size:decrease";
            const string zoom = "pane.zoom";
            var apply = Find<Button>("ApplyAlcShortcuts");
            string Chord(string action) => Find<TextBlock>($"ShortcutChord_{action}").Text!;
            void Click(string name)
            {
                Find<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Dispatcher.UIThread.RunJobs();
            }
            void Record(string action, Key key, RawInputModifiers mods, PhysicalKey physical)
            {
                Click($"RecordShortcut_{action}");
                window.KeyPress(key, mods, physical, "");
                window.KeyRelease(key, mods, physical, "");
                Dispatcher.UIThread.RunJobs();
            }
            Record(increase, Key.K, RawInputModifiers.Control, PhysicalKey.K);
            if (Chord(increase) != "Ctrl+K")
                throw new InvalidOperationException("The visible recorder did not capture Ctrl+K.");
            Record(decrease, Key.K, RawInputModifiers.Control, PhysicalKey.K);
            if (apply.IsEnabled) throw new InvalidOperationException("Two text actions accepted the same Ctrl shortcut.");
            Record(decrease, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);
            if (edit.IsCompleted) throw new InvalidOperationException("Escape during recording closed the editor.");
            Click("ResetKeyboard");
            Record(zoom, Key.P, RawInputModifiers.Control | RawInputModifiers.Shift, PhysicalKey.P);
            if (apply.IsEnabled) throw new InvalidOperationException("Duplicate palette shortcut enabled Apply.");
            Record(zoom, Key.J, RawInputModifiers.Alt, PhysicalKey.J);
            if (!apply.IsEnabled || Chord(zoom) != "Alt+J")
                throw new InvalidOperationException("Unique pane shortcut blocked Apply.");
            Click($"DisableShortcut_{zoom}");
            if (Chord(zoom) != "Disabled") throw new InvalidOperationException("Disable did not remove the shortcut.");
            Click("ResetKeyboard");
            if (Chord(zoom) != "Ctrl+Shift+Z")
                throw new InvalidOperationException("Reset keyboard did not restore the default shortcut.");
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, "");
            window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, "");
            Dispatcher.UIThread.RunJobs();
            if (!edit.IsCompletedSuccessfully) throw new InvalidOperationException("Keyboard editor did not cancel.");
            if (!Guid.TryParse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE"), out var instance) || instance == Guid.Empty)
                throw new InvalidOperationException("Shortcut persistence test requires isolated preferences.");
            const string palette = "commands.palette";
            const RawInputModifiers chord = RawInputModifiers.Control | RawInputModifiers.Shift;
            var store = DesktopPreferencesStore.Open();
            var original = store.Read().Preferences.Shortcuts;
            var other = new TerminalWindow(true) { Width = 1150 };
            try
            {
                var change = (Task)editor.Invoke(window, null)!;
                Dispatcher.UIThread.RunJobs();
                Record(palette, Key.K, chord, PhysicalKey.K);
                Click("ApplyAlcShortcuts");
                if (!change.IsCompletedSuccessfully) throw new InvalidOperationException("First window did not save.");

                other.Show();
                var reopen = (Task)editor.Invoke(other, null)!;
                Dispatcher.UIThread.RunJobs();
                var choice = other.GetVisualDescendants().OfType<TextBlock>()
                    .Single(c => c.Name == $"ShortcutChord_{palette}");
                if (choice.Text != "Ctrl+Shift+K")
                    throw new InvalidOperationException("Second window did not read the saved shortcut.");
                other.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, "");
                other.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, "");
                Dispatcher.UIThread.RunJobs();
                if (!reopen.IsCompletedSuccessfully) throw new InvalidOperationException("Second editor did not cancel.");
                other.KeyPress(Key.K, chord, PhysicalKey.K, "");
                other.KeyRelease(Key.K, chord, PhysicalKey.K, "");
                Dispatcher.UIThread.RunJobs();
                if (!other.GetVisualDescendants().OfType<TextBox>().Single(c => c.Name == "PaletteInput").IsFocused)
                    throw new InvalidOperationException("Cancel lost the shortcut committed by the first window.");
            }
            finally
            {
                other.Close();
                store.Update(current => current with { Shortcuts = original });
            }
            Console.WriteLine("PASS keyboard settings resize, filtering, conflict, reset and Escape");
        }
        finally { window.Close(); }
    }
}
