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
            new(Colors.Aqua), new(Colors.Gray), new(Colors.Red), () => true, _ => { }, _ => { },
            TestApplication.Services.SignIns);
        var window = new Window { Width = 900, Height = 560, Content = settings };
        window.Show();
        try
        {
            settings.Render(new("Carbon", "Carbon", false, null, default,
                ShortcutSelection.Default.With("pane.zoom", new KeyChord(Key.J, KeyModifiers.Control | KeyModifiers.Shift))));
            var input = settings.GetVisualDescendants().OfType<TextBox>().Single(b => b.Name == "SettingsSearchQuery");
            var result = settings.GetVisualDescendants().OfType<StackPanel>().Single(panel => panel.Name == "SettingsSearchResults");
            foreach (var (width, query, expected) in new[] { (900, "ctrl+shift+j", true), (340, "focus pane left", true), (730, "zz-no-match", false) })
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
            if (!settings.GetVisualDescendants().OfType<TextBox>().Any(b => b.Name == "KeyboardCatalogFilter" && b.IsFocused &&
                    b.Text == "ctrl+shift+j"))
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
        ConnectedFixture.ShowEmptyScreen(window);
        Dispatcher.UIThread.RunJobs();
        var inherited = new Pane(new WorkspacePane(Guid.NewGuid(), null), _ => { }, TerminalTheme.Carbon,
            null, ConnectedFixture.Agents);
        var custom = new Pane(new WorkspacePane(Guid.NewGuid(), null), _ => { }, TerminalTheme.Carbon,
            null, ConnectedFixture.Agents);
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
                ConnectedFixture.ShowEmptyScreen(reopened);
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
        if (!Guid.TryParse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE"), out var instance) || instance == Guid.Empty)
            throw new InvalidOperationException("Shortcut persistence test requires isolated preferences.");
        const string zoom = "pane.zoom", palette = "commands.palette";
        const RawInputModifiers chord = RawInputModifiers.Control | RawInputModifiers.Shift;
        var store = DesktopPreferencesStore.Open();
        var original = store.Read().Preferences.Shortcuts;
        var window = new TerminalWindow(true) { Width = 900, Height = 700 };
        var other = new TerminalWindow(true) { Width = 1150 };
        window.Show();
        other.Show();
        try
        {
            Open(window);
            Open(other);
            T Find<T>(Window owner, string name) where T : Control =>
                owner.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);
            Button Keys(Window owner, string action) => Find<Button>(owner, $"ShortcutKeys_{action}");
            void Click(string name)
            {
                Find<Button>(window, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Dispatcher.UIThread.RunJobs();
            }
            void Press(Key key, RawInputModifiers mods, PhysicalKey physical)
            {
                window.KeyPress(key, mods, physical, "");
                window.KeyRelease(key, mods, physical, "");
                Dispatcher.UIThread.RunJobs();
            }
            void Expect(string action, string text)
            {
                if (Keys(window, action).Content as string != text || Keys(other, action).Content as string != text)
                    throw new InvalidOperationException($"{action} does not read {text} in both windows.");
            }
            void Record(string action, Key key, RawInputModifiers mods, PhysicalKey physical)
            {
                Click($"ShortcutKeys_{action}");
                Press(key, mods, physical);
            }

            Record(zoom, Key.J, RawInputModifiers.Alt, PhysicalKey.J);
            Press(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);
            Expect(zoom, "Ctrl+Shift+Z");
            Record(zoom, Key.J, RawInputModifiers.Alt, PhysicalKey.J);
            Press(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter);
            Expect(zoom, "Alt+J");
            // Recording the palette's keys records them and leaves the palette closed.
            Record(zoom, Key.P, chord, PhysicalKey.P);
            if (window.GetVisualDescendants().OfType<TextBox>().Any(box => box.Name == "PaletteInput" && box.IsFocused))
                throw new InvalidOperationException("Recording opened the palette.");
            Click($"ShortcutMove_{zoom}");
            Expect(zoom, "Ctrl+Shift+P");
            Expect(palette, "Not set");
            Click($"ShortcutKeys_{zoom}");
            Click($"ShortcutRemove_{zoom}");
            Expect(zoom, "Not set");
            Click($"ShortcutKeys_{zoom}");
            Click($"ShortcutReset_{zoom}");
            Expect(zoom, "Ctrl+Shift+Z");
            Console.WriteLine("PASS keyboard page records, cancels, moves, removes and resets in every window");
        }
        finally
        {
            other.Close();
            window.Close();
            store.Update(current => current with { Shortcuts = original });
        }

        static void Open(TerminalWindow window)
        {
            var open = (Task)typeof(TerminalWindow).GetMethod("OpenSettingsAsync",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.Invoke(window, null)!;
            open.GetAwaiter().GetResult();
            Dispatcher.UIThread.RunJobs();
            window.GetVisualDescendants().OfType<SettingsView>().Single().NavigateTo(new("keyboard"));
            Dispatcher.UIThread.RunJobs();
        }
    }
}
