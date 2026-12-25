using System.Reflection;
using AL.Desktop;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

/// <summary>Keys on the focused terminal of a pane: the shortcuts of a pane window and the menu keys.</summary>
internal static class PaneKeyChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;

    internal static void Run()
    {
        var context = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new AvaloniaSynchronizationContext());
        using var host = new SubstituteSessionHost();
        var window = new PaneWorkspaceWindow(null, null);
        host.Serve((SessionController)Field("directory"));
        try
        {
            window.Show();
            // The first pane arrives from the host after the window is shown.
            var panes = (Dictionary<Guid, WorkspacePaneView>)Field("panes");
            SubstituteSessionHost.WaitUntil(() => panes.Count > 0, "Pane keys: the pane window opened no pane.");
            var pane = panes.Values.First();
            var terminal = pane.Terminal;
            // As when the pane may type.
            terminal.CanWrite = true;
            var sent = new List<string>();
            terminal.Input += text => { sent.Add(text); return Task.CompletedTask; };

            var changed = ShortcutSelection.Default.With("terminal.bottom", new KeyChord(Key.F8))
                .Store(DesktopPreferences.Default);
            typeof(PaneWorkspaceWindow).GetMethod("RefreshInputPreferences", Members)!.Invoke(window, [changed]);
            var taken = false;
            terminal.AddHandler(InputElement.KeyDownEvent, (_, e) => taken |= e.Key == Key.F8 && e.Handled,
                RoutingStrategies.Tunnel, handledEventsToo: true);
            Press(Key.F8, PhysicalKey.F8, RawInputModifiers.None);
            Require(taken && sent.Count == 0, "Scroll to bottom is not carried out in a pane window");

            foreach (var (key, physical, modifiers) in new[]
                     {
                         (Key.Apps, PhysicalKey.ContextMenu, RawInputModifiers.None),
                         (Key.F10, PhysicalKey.F10, RawInputModifiers.Shift)
                     })
            {
                var menu = pane.ContextMenu!;
                Press(key, physical, modifiers);
                Require(menu.IsOpen, $"{modifiers} {key} opens no pane menu");
                Require(sent.Count == 0, $"{modifiers} {key} opens the menu and also reaches the program");
                menu.Close();
                Dispatcher.UIThread.RunJobs();
            }

            void Press(Key key, PhysicalKey physical, RawInputModifiers modifiers)
            {
                terminal.Focus();
                Dispatcher.UIThread.RunJobs();
                Require(terminal.IsFocused, "the terminal of the pane takes no focus");
                window.KeyPress(key, modifiers, physical, "");
                window.KeyRelease(key, modifiers, physical, "");
                Dispatcher.UIThread.RunJobs();
            }
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
            SynchronizationContext.SetSynchronizationContext(context);
        }
        Console.WriteLine("PASS a pane window scrolls to the bottom by its shortcut; the menu keys open the pane menu");

        object Field(string name) => typeof(PaneWorkspaceWindow).GetField(name, Members)!.GetValue(window)!;
    }

    private static void Require(bool success, string message)
    {
        if (!success) throw new InvalidOperationException("Pane keys: " + message);
    }
}
