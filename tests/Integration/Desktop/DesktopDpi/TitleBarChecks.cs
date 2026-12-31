using System.Diagnostics;
using System.Reflection;
using AL.Desktop;
using AL.Session.Contracts;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

// The title bar and the screen row at the narrowest, a middle and a wide window.
internal static class TitleBarChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private const int DragSpace = 40;

    internal static void Run(Action<Window, double> setScaling)
    {
        foreach (var scale in new[] { 1.0, 1.5, 2.0 })
            foreach (var width in new[] { 740, 900, 1200 })
            {
                var window = Open(setScaling, width, scale);
                try
                {
                    var label = $"{width} at {scale}";
                    CheckTitleBar(window, label);
                    CheckScreenRow(window, 0, label);
                    VisualConsistencyChecks.Capture(window, TerminalTheme.Carbon, scale, $"title-bar-{width}-0");
                    ShowScreens(window, 1);
                    CheckScreenRow(window, 1, label);
                    VisualConsistencyChecks.Capture(window, TerminalTheme.Carbon, scale, $"title-bar-{width}-1");
                    ShowScreens(window, 23);
                    ShowScreens(window, 24);
                    CheckActiveTabInView(window, $"{label}, after a screen is added");
                    window.Width = 740;
                    Flush(window);
                    CheckActiveTabInView(window, $"{label}, after the window narrows");
                    window.Width = width;
                    Flush(window);
                    CheckActiveTabInView(window, $"{label}, after the window is restored");
                    CheckWheel(window, "ScreenNavigation", label);
                    CheckScreenRow(window, 24, label);
                    VisualConsistencyChecks.Capture(window, TerminalTheme.Carbon, scale, $"title-bar-{width}-24");
                    CheckManySessions(window, label);
                }
                finally { window.Close(); }
            }
        CheckResizeFromWide(setScaling);
        CheckKeyboardOrder(setScaling);
        CheckPanelStates(setScaling);
        CheckMenuAndSettings(setScaling);
        Console.WriteLine("PASS title bar order and drag space, one + after the screen tabs with 0, 1 and 24 screens at 740-1200 and 100-200%");
    }

    private static TerminalWindow Open(Action<Window, double> setScaling, int width, double scale)
    {
        var window = (TerminalWindow)Activator.CreateInstance(typeof(TerminalWindow), Members, null, [true], null)!;
        window.Width = width;
        window.Height = 440;
        window.Show();
        setScaling(window, scale);
        Flush(window);
        return window;
    }

    private static void CheckTitleBar(TerminalWindow window, string label)
    {
        var chrome = Find<Border>(window, "WorkspaceChrome");
        var buttons = chrome.GetVisualDescendants().OfType<Button>().Where(button => button.IsEffectivelyVisible)
            .OrderBy(button => Left(window, button)).ToArray();
        var names = buttons.Select(button => button.Name?.StartsWith("FullSessionTab_") == true ? "session" : button.Name);
        string[] expected = ["ToggleAlHome", "ToggleSessionOverview", "session", "CloseSession", "OpenCommandPalette",
            .. (VoiceProcess.Installed ? new[] { "VoicePrompt" } : Array.Empty<string>()), "ToggleSettings",
            "ToggleInspector", "ToggleFullScreen", "MinimizeWindow", "MaximizeWindow", "CloseWindow"];
        Check(names.SequenceEqual(expected), $"{label}: the title bar holds {string.Join(", ", names)}");
        CheckInside(window, buttons, label);
        foreach (var (name, tip) in new[]
        {
            ("ToggleAlHome", "Home · Ctrl+Shift+H"), ("ToggleSessionOverview", "Explorer · Ctrl+Shift+O"),
            ("ToggleSettings", "Settings"), ("ToggleInspector", "Details · Ctrl+Shift+I"),
            ("ToggleFullScreen", "Full screen · F11")
        })
            Check(Equals(ToolTip.GetTip(Find<Button>(window, name)), tip), $"{label}: tooltip of {name}");

        var finder = Find<Button>(window, "OpenCommandPalette");
        var text = finder.GetVisualDescendants().OfType<TextBlock>()
            .Single(block => block.Text == "Find a command or session");
        Check(text.IsEffectivelyVisible == window.ClientSize.Width > 1100 &&
            (text.IsEffectivelyVisible || Math.Abs(finder.Bounds.Width - 26) < 1), $"{label}: width of the command search");
        CheckDragSpace(window, label);
    }

    private static void CheckDragSpace(TerminalWindow window, string label)
    {
        var tabs = Find<ScrollViewer>(window, "SessionNavigation");
        var finder = Find<Button>(window, "OpenCommandPalette");
        var from = Left(window, tabs) + tabs.Bounds.Width;
        var to = Left(window, finder);
        Check(to - from >= DragSpace - 1, $"{label}: {to - from:0} px are left to drag the window");
        var middle = Find<Border>(window, "WorkspaceChrome").Bounds.Height / 2;
        foreach (var x in new[] { from + 2, to - 3 })
        {
            IInputElement? hit = null;
            Check(Settles(window, () => (hit = window.InputHitTest(new Point(x, middle))) is Border
                { Background: { } fill, Child: null } && fill == Brushes.Transparent),
                $"{label}: no drag region at {x:0}, but {(hit as Control)?.Name ?? hit?.GetType().Name ?? "nothing"}");
        }
    }

    // A hit test answers for the last rendered frame, not for the last layout pass, and the headless render
    // timer may not have run since. So frames are rendered until the answer is there, for a bounded time.
    private static bool Settles(Window window, Func<bool> condition)
    {
        var timer = Stopwatch.StartNew();
        while (true)
        {
            Render(window);
            if (condition()) return true;
            if (timer.Elapsed > TimeSpan.FromSeconds(5)) return false;
        }
    }

    private static void Render(Window window)
    {
        Flush(window);
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Flush(window);
    }

    private static void CheckScreenRow(TerminalWindow window, int screens, string label)
    {
        label = $"{label}, {screens} screens";
        var row = Find<Border>(window, "ScreenRow");
        var navigation = Find<ScrollViewer>(window, "ScreenNavigation");
        var add = Find<Button>(window, "NewTerminalTab");
        var options = Find<Button>(window, "NewTabOptions");
        var tabs = (StackPanel)navigation.Content!;
        Check(row.IsEffectivelyVisible && Math.Abs(row.Bounds.Height - 26) < 1, $"{label}: the screen row is not shown");
        Check(tabs.Children.Count == screens, $"{label}: {tabs.Children.Count} tabs");
        Check(add.IsEffectivelyVisible && options.IsEffectivelyVisible, $"{label}: the buttons are hidden");
        CheckInside(window, [add, options], label);
        var chrome = Find<Border>(window, "WorkspaceChrome");
        Check(add.TranslatePoint(default, window)!.Value.Y >= chrome.Bounds.Height - 1, $"{label}: + is in the title bar");
        var overflows = navigation.Extent.Width > navigation.Viewport.Width + 1;
        Check(overflows == screens > 8, $"{label}: tabs {navigation.Extent.Width:0} in {navigation.Viewport.Width:0}");
        // Where the last tab ends, or at the right end of the window when the tabs scroll.
        var expected = overflows ? window.ClientSize.Width - add.Bounds.Width - options.Bounds.Width
            : screens == 0 ? 0 : Left(window, tabs.Children[^1]) + tabs.Children[^1].Bounds.Width;
        Check(Math.Abs(Left(window, add) - expected) < 2 &&
            Math.Abs(Left(window, options) - (Left(window, add) + add.Bounds.Width)) < 1,
            $"{label}: + stands at {Left(window, add):0}, not at {expected:0}");
        foreach (var tab in tabs.Children)
        {
            tab.BringIntoView();
            Flush(window);
            var x = tab.TranslatePoint(default, navigation)!.Value.X;
            Check(x >= -1 && x + tab.Bounds.Width <= navigation.Viewport.Width + 1, $"{label}: a tab is out of reach");
        }
    }

    // A headless run has no other windows, so wide content stands for many sessions.
    private static void CheckManySessions(TerminalWindow window, string label)
    {
        var tabs = (StackPanel)Find<ScrollViewer>(window, "SessionNavigation").Content!;
        tabs.Children.Add(new Border { Width = 2000 });
        Flush(window);
        label = $"{label}, many sessions";
        CheckDragSpace(window, label);
        CheckInside(window, Find<Border>(window, "WorkspaceChrome").GetVisualDescendants().OfType<Button>()
            .Where(button => button.IsEffectivelyVisible && button.Name != "CloseSession" &&
                button.Name?.StartsWith("FullSessionTab_") != true), label);
        CheckWheel(window, "SessionNavigation", label);

        // The active session tab, here behind the wide content, comes back into view when the window changes.
        var wide = tabs.Children[^1];
        tabs.Children.Remove(wide);
        tabs.Children.Insert(0, wide);
        var viewer = Find<ScrollViewer>(window, "SessionNavigation");
        viewer.Offset = default;
        window.Width += 20; // Not narrower: 740 is the minimum width of the window.
        Flush(window);
        var session = tabs.Children[^1];
        var x = session.TranslatePoint(default, viewer)!.Value.X;
        Check(x >= -1 && x + session.Bounds.Width <= viewer.Viewport.Width + 1, $"{label}: the active session tab is out of view");
    }

    private static void CheckActiveTabInView(TerminalWindow window, string label)
    {
        var navigation = Find<ScrollViewer>(window, "ScreenNavigation");
        var active = ((StackPanel)navigation.Content!).Children.Single(tab => tab.GetVisualDescendants().OfType<Border>()
            .Any(border => border.Name == "ActiveScreenTab"));
        var x = active.TranslatePoint(default, navigation)!.Value.X;
        Check(x >= -1 && x + active.Bounds.Width <= navigation.Viewport.Width + 1,
            $"{label}: the active tab is at {x:0} in {navigation.Viewport.Width:0}");
    }

    private static void CheckResizeFromWide(Action<Window, double> setScaling)
    {
        var window = Open(setScaling, 1200, 1);
        try
        {
            ShowScreens(window, 24);
            CheckActiveTabInView(window, "24 screens at 1200");
            window.Width = 740;
            Flush(window);
            CheckActiveTabInView(window, "24 screens narrowed to 740");
        }
        finally { window.Close(); }
    }

    // A plain vertical wheel over an overflowing row moves it sideways, both ways.
    private static void CheckWheel(TerminalWindow window, string name, string label)
    {
        var viewer = Find<ScrollViewer>(window, name);
        var point = viewer.TranslatePoint(new Point(viewer.Bounds.Width / 2, viewer.Bounds.Height / 2), window)!.Value;
        viewer.Offset = default;
        Render(window);
        window.MouseWheel(point, new Vector(0, -1));
        Flush(window);
        var moved = viewer.Offset.X;
        window.MouseWheel(point, new Vector(0, 1));
        Flush(window);
        Check(moved > 0 && viewer.Offset.X < moved, $"{label}: the wheel does not scroll {name}");
    }

    private static void CheckKeyboardOrder(Action<Window, double> setScaling)
    {
        var window = Open(setScaling, 900, 1);
        try
        {
            ShowScreens(window, 3);
            var row = (ScreenRow)Find<Border>(window, "ScreenRow");
            // Without a host "+" is disabled, and the keyboard skips disabled buttons.
            row.ShowState(canStart: true, canChoose: true, opening: false);
            Flush(window);
            var strip = (StackPanel)Find<ScrollViewer>(window, "ScreenNavigation").Content!;
            CheckTabOrder(window, strip.GetVisualDescendants().OfType<Button>()
                .Concat([Find<Button>(window, "NewTerminalTab"), Find<Button>(window, "NewTabOptions")]).ToArray(), "screen row");
            CheckTabOrder(window, Find<Border>(window, "WorkspaceChrome").GetVisualDescendants().OfType<Button>()
                .Where(button => button.IsEffectivelyVisible).OrderBy(button => Left(window, button)).ToArray(), "title bar");
        }
        finally { window.Close(); }
    }

    private static void CheckTabOrder(TerminalWindow window, Button[] expected, string label)
    {
        Check(expected.Length > 2 && expected[0].Focus(NavigationMethod.Tab), $"{label}: nothing to start from");
        foreach (var next in expected.Skip(1))
        {
            window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, "\t");
            window.KeyRelease(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, "\t");
            Flush(window);
            var focused = window.FocusManager!.GetFocusedElement();
            Check(ReferenceEquals(focused, next), $"{label}: Tab went to {(focused as Control)?.Name ?? focused?.ToString()}, " +
                $"not to {next.Name ?? AutomationProperties.GetName(next)}");
        }
    }

    private static void CheckPanelStates(Action<Window, double> setScaling)
    {
        var window = Open(setScaling, 1200, 1);
        try
        {
            foreach (var (name, label) in new[] { ("ToggleSessionOverview", "Explorer"), ("ToggleInspector", "Details") })
            {
                var button = Find<Button>(window, name);
                void Expect(string state) => Check(AutomationProperties.GetName(button) == label &&
                    AutomationProperties.GetItemStatus(button) == state, $"{label} does not say that it is {state}");
                Expect("Closed");
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Flush(window);
                Expect("Open");
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Flush(window);
                Expect("Closed");
            }
        }
        finally { window.Close(); }
    }

    private static void CheckMenuAndSettings(Action<Window, double> setScaling)
    {
        var window = Open(setScaling, 740, 1);
        try
        {
            var options = Find<Button>(window, "NewTabOptions");
            Check(AutomationProperties.GetName(options) == "New screen options", "name of the chevron");
            options.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Flush(window);
            var menu = (MenuFlyout)FlyoutBase.GetAttachedFlyout(options)!;
            var headers = menu.Items.OfType<MenuItem>()
                .Select(item => item.Header is TextBlock block ? block.Text : item.Header as string).ToList();
            var create = headers.IndexOf("New session…");
            Check(headers.IndexOf("New screen") == 0 && create > 0 && headers[^1] == "Open session…" && create < headers.Count - 1,
                "the menu of the chevron holds " + string.Join(", ", headers));
            menu.Hide();

            var tools = typeof(TerminalWindow).GetField("tools", Members)!.GetValue(window)!;
            var page = tools.GetType().GetProperty("Current", Members)!;
            Find<Button>(window, "ToggleSettings").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Flush(window);
            Check(Equals(page.GetValue(tools), "Settings"), "the gear did not open Settings");
            Check(Find<Button>(window, "NewTerminalTab").IsEffectivelyVisible, "a tool page hides the screen row");

            var commands = (IEnumerable<WorkspaceCommand>)typeof(TerminalWindow).GetMethod("Commands", Members)!
                .Invoke(window, null)!;
            var titles = commands.Select(command => command.Title).ToArray();
            Check(!titles.Any(title => title is "Hide screen tabs" or "Show screen tabs") &&
                titles.Contains("Hide session tabs") && titles.Contains("Reconnect to the session host"), "commands of the tab rows");
        }
        finally { window.Close(); }
    }

    // The screens shown before stay and new ones are added after them.
    private static void ShowScreens(TerminalWindow window, int count)
    {
        var shown = window.Controller.Sessions.ToArray();
        var sessions = shown.Concat(Enumerable.Range(shown.Length, count - shown.Length)
            .Select(i => new SessionInfo(Guid.NewGuid(), "powershell", 12100 + i, 1, 1, true, false))).ToArray();
        window.Controller.GetType().GetProperty("Sessions", Members)!.SetValue(window.Controller, sessions);
        var names = (Dictionary<Guid, string>)typeof(TerminalWindow).GetField("screenNames", Members)!.GetValue(window)!;
        foreach (var session in sessions)
            window.RefreshInventory(sessions, session, connected: true);
        // Long names, as a person can give them.
        var views = (WorkspaceTabs)typeof(TerminalWindow).GetProperty("tabs", Members)!.GetValue(window)!;
        if (count > 1)
            foreach (var view in views.Views)
                names[view.ViewId] = "A screen with a long name that a person typed";
        window.RefreshInventory(sessions, sessions.LastOrDefault(), connected: true);
        window.GetType().GetMethod("RenderScreenTabs", Members)!.Invoke(window, null);
        Flush(window);
    }

    private static void CheckInside(Window window, IEnumerable<Control> controls, string label)
    {
        foreach (var control in controls)
        {
            var x = Left(window, control);
            Check(control.Bounds.Width > 0 && x >= -1 && x + control.Bounds.Width <= window.ClientSize.Width + 1,
                $"{label}: {control.Name} is clipped at {x:0}, width {control.Bounds.Width:0}");
        }
    }

    private static double Left(Window window, Control control) => control.TranslatePoint(default, window)!.Value.X;

    private static T Find<T>(Window window, string name) where T : Control =>
        window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);

    private static void Flush(Window window)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();
    }

    private static void Check(bool result, string description)
    {
        if (!result) throw new InvalidOperationException("Title bar: " + description);
    }
}
