using System.Reflection;
using AL.Desktop;
using AL.Session.Contracts;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;

/// <summary>Scratch tool of a UX review: renders the main views to PNG files. Not part of the product.</summary>
internal static class UxTour
{
    const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    const RawInputModifiers Chord = RawInputModifiers.Control | RawInputModifiers.Shift;
    static string folder = "";
    static int index;

    internal static void Run(string directory)
    {
        folder = Directory.CreateDirectory(directory).FullName;
        foreach (var live in new[] { false, true })
        {
            var window = new TerminalWindow(diagnostic: true) { Width = 1200, Height = 760 };
            window.Show();
            Settle(window);
            var mode = live ? "live" : "empty";
            if (live)
            {
                var controller = typeof(TerminalWindow).GetField("controller", Members)!.GetValue(window)!;
                SessionInfo[] sessions =
                [
                    new(Guid.NewGuid(), "powershell", 10001, 1, 1, true, false),
                    new(Guid.NewGuid(), "pwsh", 10002, 1, 1, true, false),
                    new(Guid.NewGuid(), "cmd", 10003, 1, 1, true, false)
                ];
                controller.GetType().GetProperty("Sessions", Members)!.SetValue(controller, sessions);
                foreach (var session in sessions) window.RefreshInventory(sessions, session, connected: true);
                Settle(window);
            }
            Shot(window, mode, "start");
            var tools = (WorkspaceToolHost)typeof(TerminalWindow).GetField("tools", Members)!.GetValue(window)!;
            foreach (var page in new[] { "Home", "Sessions", "Agent history", "Resources", "Layouts", "Connections", "Settings" })
                Try(page, () =>
                {
                    Wait(window, tools.OpenAsync(page));
                    Settle(window);
                    Shot(window, mode, "tool-" + page.Replace(' ', '-'));
                    return Task.CompletedTask;
                });
            if (!live)
            {
                var settings = window.GetVisualDescendants().OfType<SettingsView>().Single();
                foreach (var target in new[] { "themes", "typography", "effects", "terminal", "sessions", "keyboard", "agents" })
                    Try(target, () =>
                    {
                        settings.NavigateTo(new(target));
                        Settle(window);
                        Shot(window, mode, "settings-" + target);
                        return Task.CompletedTask;
                    });
            }
            Wait(window, tools.ReturnToTerminalAsync());
            Settle(window);
            foreach (var (key, physical, name) in new[]
                     {
                         (Key.P, PhysicalKey.P, "palette"), (Key.Space, PhysicalKey.Space, "commands"),
                         (Key.O, PhysicalKey.O, "explorer"), (Key.I, PhysicalKey.I, "inspector"),
                         (Key.F, PhysicalKey.F, "find")
                     })
                Try(name, () =>
                {
                    Press(window, key, Chord, physical);
                    Settle(window);
                    Shot(window, mode, "key-" + name);
                    if (name == "palette")
                    {
                        foreach (var query in new[] { "split", "session", "close", "new" })
                        {
                            window.KeyTextInput(query);
                            Settle(window);
                            Shot(window, mode, "palette-" + query);
                            for (var i = 0; i < query.Length; i++) Press(window, Key.Back, RawInputModifiers.None, PhysicalKey.Backspace);
                        }
                        for (var page = 1; page <= 6; page++)
                        {
                            for (var i = 0; i < 9; i++) Press(window, Key.Down, RawInputModifiers.None, PhysicalKey.ArrowDown);
                            Settle(window);
                            Shot(window, mode, "palette-page" + page);
                        }
                    }
                    if (name != "explorer")
                    {
                        Press(window, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);
                        Settle(window);
                    }
                    return Task.CompletedTask;
                });
            foreach (var button in new[] { "ToggleSessionOverview", "ChooseTerminalTheme", "NewTabOptions", "ToggleAlHome" })
                Try(button, () =>
                {
                    var control = window.GetVisualDescendants().OfType<Button>().First(b => b.Name == button);
                    control.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Settle(window);
                    Shot(window, mode, "button-" + button);
                    Press(window, Key.Escape, RawInputModifiers.None, PhysicalKey.Escape);
                    Settle(window);
                    return Task.CompletedTask;
                });
            foreach (var (name, open) in new (string, Func<Task>)[]
                     { ("session-manager", window.ShowManagerAsync), ("session-recovery", window.ShowSessionRecoveryAsync) })
                Try(name, () =>
                {
                    _ = open();
                    for (var i = 0; i < 40 && !AlDialogHost.For(window).IsOpen; i++) { Settle(window); Thread.Sleep(25); }
                    Settle(window);
                    Shot(window, mode, "dialog-" + name);
                    AlDialogHost.For(window).Cancel();
                    Settle(window);
                    return Task.CompletedTask;
                });
            foreach (var width in new[] { 900, 640 })
            {
                window.Width = width;
                window.Height = 520;
                Settle(window);
                Shot(window, mode, "width-" + width);
            }
            // Names of every button, for the review of icon-only controls.
            var lines = window.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible)
                .Select(b => $"{b.Name}\t{b.Content as string}\t{ToolTip.GetTip(b)}\t{Avalonia.Automation.AutomationProperties.GetName(b)}\t{b.Bounds.Width:0}x{b.Bounds.Height:0}");
            File.WriteAllLines(Path.Combine(folder, mode + "-buttons.tsv"), lines);
            window.Close();
        }
        Console.WriteLine($"UX tour: {index} pictures in {folder}");
    }

    static void Wait(Window window, Task task)
    {
        var watch = System.Diagnostics.Stopwatch.StartNew();
        while (!task.IsCompleted && watch.Elapsed < TimeSpan.FromSeconds(6))
        {
            Dispatcher.UIThread.RunJobs();
            Thread.Sleep(10);
        }
        if (!task.IsCompleted) Console.WriteLine("  (still waiting after 6 s)");
    }

    static void Try(string name, Func<Task> step)
    {
        try { step(); }
        catch (Exception error) { Console.WriteLine($"SKIP {name}: {error.GetType().Name}: {error.Message}"); }
    }

    static void Press(Window window, Key key, RawInputModifiers modifiers, PhysicalKey physical)
    {
        window.KeyPress(key, modifiers, physical, "");
        window.KeyRelease(key, modifiers, physical, "");
    }

    static void Settle(Window window)
    {
        for (var i = 0; i < 6; i++)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            Thread.Sleep(15);
        }
    }

    static void Shot(Window window, string mode, string view)
    {
        var size = new PixelSize((int)window.ClientSize.Width, (int)window.ClientSize.Height);
        using var bitmap = new RenderTargetBitmap(size, new Vector(96, 96));
        bitmap.Render(window);
        bitmap.Save(Path.Combine(folder, $"{mode}-{++index:00}-{view}.png"));
    }
}
