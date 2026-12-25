using System.Reflection;
using AL.Desktop;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

/// <summary>Keys on a pane: the shortcuts of a pane window and the menu keys, on its terminal and on More.</summary>
internal static class PaneKeyChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.NonPublic;

    internal static void Run()
    {
        var context = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new AvaloniaSynchronizationContext());
        using var host = new SubstituteSessionHost();
        // Windows also opens a menu with Shift+F10. The headless platform has the Menu key alone.
        var gestures = Application.Current!.PlatformSettings!.HotkeyConfiguration.OpenContextMenu;
        var windows = new KeyGesture(Key.F10, KeyModifiers.Shift);
        gestures.Add(windows);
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
            Press(terminal, Key.F8, PhysicalKey.F8, RawInputModifiers.None);
            Require(taken && sent.Count == 0, "Scroll to bottom is not carried out in a pane window");

            var menu = pane.ContextMenu!;
            Press(terminal, Key.Apps, PhysicalKey.ContextMenu, RawInputModifiers.None);
            Require(menu.IsOpen && sent.Count == 0, "the Menu key on the terminal opens no pane menu");
            Close();
            Press(terminal, Key.F10, PhysicalKey.F10, RawInputModifiers.Shift);
            Require(!menu.IsOpen, "Shift+F10 on the terminal opens a menu");
            Require(sent is ["\u001b[21;2~"], "Shift+F10 does not reach the program");

            var more = pane.Header.GetVisualDescendants().OfType<Button>()
                .Single(button => AutomationProperties.GetName(button) == "More");
            Press(more, Key.Apps, PhysicalKey.ContextMenu, RawInputModifiers.None);
            Require(menu.IsOpen, "the Menu key on More opens no pane menu");
            Close();
            Press(more, Key.F10, PhysicalKey.F10, RawInputModifiers.Shift);
            Require(menu.IsOpen, "Shift+F10 on More opens no pane menu");
            Close();

            void Close()
            {
                menu.Close();
                Dispatcher.UIThread.RunJobs();
            }

            void Press(Control target, Key key, PhysicalKey physical, RawInputModifiers modifiers)
            {
                target.Focus();
                Dispatcher.UIThread.RunJobs();
                Require(target.IsFocused, $"{target.GetType().Name} of the pane takes no focus");
                window.KeyPress(key, modifiers, physical, "");
                window.KeyRelease(key, modifiers, physical, "");
                Dispatcher.UIThread.RunJobs();
            }
        }
        finally
        {
            window.Close();
            Dispatcher.UIThread.RunJobs();
            gestures.Remove(windows);
            SynchronizationContext.SetSynchronizationContext(context);
        }
        Console.WriteLine("PASS a pane window scrolls to the bottom by its shortcut; the menu keys reach the menu or the program");

        object Field(string name) => typeof(PaneWorkspaceWindow).GetField(name, Members)!.GetValue(window)!;
    }

    private static void Require(bool success, string message)
    {
        if (!success) throw new InvalidOperationException("Pane keys: " + message);
    }
}
