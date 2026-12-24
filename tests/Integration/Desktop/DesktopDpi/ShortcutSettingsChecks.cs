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
            new(Colors.Aqua), new(Colors.Gray), () => true, _ => { }, _ => { });
        var window = new Window { Width = 900, Height = 560, Content = settings };
        window.Show();
        try
        {
            settings.Render(new("Carbon", "Carbon", "Automatic", "Automatic", new string('ż', 110),
                null, default, "Focus left Ctrl+Shift+J"));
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
            window.GetVisualDescendants().OfType<SettingsView>().Single().NavigateTo(new("typography"));
            void Choose(string name)
            {
                var button = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == name);
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Dispatcher.UIThread.RunJobs();
                if (button.BorderThickness.Left != 2)
                    throw new InvalidOperationException("Font size was not selected: " + name);
            }
            Choose("TerminalFont20");
            if (window.Terminal.TerminalFontSize != effectiveOriginal || inherited.Terminal.TerminalFontSize != effectiveOriginal ||
                custom.Terminal.TerminalFontSize != 15 || store.Read().Preferences.TerminalFontSize != original)
                throw new InvalidOperationException("Terminal font draft escaped before Apply or lost an explicit override.");
            window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "ApplySettings")
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            if (window.Terminal.TerminalFontSize != 20 || inherited.Terminal.TerminalFontSize != 20 ||
                custom.Terminal.TerminalFontSize != 15 || store.Read().Preferences.TerminalFontSize != 20)
                throw new InvalidOperationException("Apply did not persist the size or preserve an explicit override.");
            var reopened = new TerminalWindow(true);
            try
            {
                reopened.Show();
                Dispatcher.UIThread.RunJobs();
                if (reopened.Terminal.TerminalFontSize != 20)
                    throw new InvalidOperationException("New window did not inherit the saved terminal font.");
            }
            finally { reopened.Close(); }
            Choose("ResetTerminalFont");
            window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "DiscardSettings")
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Dispatcher.UIThread.RunJobs();
            if (window.Terminal.TerminalFontSize != 20 || inherited.Terminal.TerminalFontSize != 20)
                throw new InvalidOperationException("Discard did not restore the committed terminal size.");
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
            var left = Find<ComboBox>("PaneShortcut2");
            var apply = Find<Button>("ApplyAlcShortcuts");
            void Record(int index, Key key, RawInputModifiers mods, PhysicalKey physical)
            {
                Find<Button>($"RecordShortcut{index}").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                window.KeyPress(key, mods, physical, "");
                window.KeyRelease(key, mods, physical, "");
                Dispatcher.UIThread.RunJobs();
            }
            Record(8, Key.K, RawInputModifiers.Control, PhysicalKey.K);
            if (Find<ComboBox>("PaneShortcut8").SelectedIndex != ShortcutSelection.IndexOf(Key.K))
                throw new InvalidOperationException("The visible recorder did not capture Ctrl+K.");
            Record(9, Key.K, RawInputModifiers.Control, PhysicalKey.K);
            if (apply.IsEnabled) throw new InvalidOperationException("Two text actions accepted the same Ctrl shortcut.");
            Record(9, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);
            if (edit.IsCompleted) throw new InvalidOperationException("Escape during recording closed the editor.");
            Find<Button>("ResetKeyboard").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            left.SelectedIndex = ShortcutSelection.IndexOf(Key.P);
            if (apply.IsEnabled) throw new InvalidOperationException("Duplicate palette shortcut enabled Apply.");
            left.SelectedIndex = ShortcutSelection.IndexOf(Key.J);
            if (!apply.IsEnabled) throw new InvalidOperationException("Unique pane shortcut blocked Apply.");
            Find<Button>("ResetKeyboard").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (left.SelectedIndex != ShortcutSelection.IndexOf(null))
                throw new InvalidOperationException("Reset keyboard did not disable pane shortcut.");
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, "");
            window.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, "");
            Dispatcher.UIThread.RunJobs();
            if (!edit.IsCompletedSuccessfully) throw new InvalidOperationException("Keyboard editor did not cancel.");
            if (!Guid.TryParse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE"), out var instance) || instance == Guid.Empty)
                throw new InvalidOperationException("Shortcut persistence test requires isolated preferences.");
            var store = DesktopPreferencesStore.Open();
            var original = store.Read().Preferences.PaletteShortcut;
            var other = new TerminalWindow(true) { Width = 1150 };
            try
            {
                var change = (Task)editor.Invoke(window, null)!;
                Dispatcher.UIThread.RunJobs();
                Find<ComboBox>("PaletteShortcutChoices").SelectedIndex = ShortcutSelection.IndexOf(Key.K);
                Find<Button>("ApplyAlcShortcuts").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Dispatcher.UIThread.RunJobs();
                if (!change.IsCompletedSuccessfully) throw new InvalidOperationException("First window did not save.");

                other.Show();
                var reopen = (Task)editor.Invoke(other, null)!;
                Dispatcher.UIThread.RunJobs();
                var choice = other.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "PaletteShortcutChoices");
                if (choice.SelectedIndex != ShortcutSelection.IndexOf(Key.K))
                    throw new InvalidOperationException("Second window did not read the saved shortcut.");
                choice.SelectedIndex = ShortcutSelection.IndexOf(Key.A);
                other.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, "");
                other.KeyRelease(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, "");
                Dispatcher.UIThread.RunJobs();
                if (!reopen.IsCompletedSuccessfully) throw new InvalidOperationException("Second editor did not cancel.");
                const RawInputModifiers chord = RawInputModifiers.Control | RawInputModifiers.Shift;
                other.KeyPress(Key.K, chord, PhysicalKey.K, "");
                other.KeyRelease(Key.K, chord, PhysicalKey.K, "");
                Dispatcher.UIThread.RunJobs();
                if (!other.GetVisualDescendants().OfType<TextBox>().Single(c => c.Name == "PaletteInput").IsFocused)
                    throw new InvalidOperationException("Cancel lost the shortcut committed by the first window.");
            }
            finally
            {
                other.Close();
                store.Update(current => current with { PaletteShortcut = original });
            }
            Console.WriteLine("PASS keyboard settings resize, filtering, conflict, reset and Escape");
        }
        finally { window.Close(); }
    }
}
