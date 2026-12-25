using AL.Desktop;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.VisualTree;

/// <summary>A closed list of Settings saves nothing that the person did not pick: the wheel and the keys leave it.</summary>
internal static class SettingsListChecks
{
    internal static void Run()
    {
        var store = DesktopPreferencesStore.Open();
        var original = store.Read().Preferences;
        store.Update(_ => DesktopPreferences.Default);
        var wrong = new List<string>();
        try
        {
            using var host = new SubstituteSessionHost { Shells = ["pwsh", "cmd"] };
            using var page = new SettingsSaveChecks.Page(new TerminalWindow(diagnostic: true));
            page.Window.Height = 420;
            host.Serve(page.Window.Controller);
            SubstituteSessionHost.Wait(page.Window.Controller.StartAsync());
            foreach (var (route, name) in new[]
                     {
                         ("appearance", "SettingsUiFamily"), ("appearance", "SettingsTerminalFamily"),
                         ("appearance", "SettingsReducedEffects"), ("terminal", "ResourceHeaderMode"),
                         ("sessions", "SettingsDefaultShell"), ("sessions", "SettingsAdmissionDomain")
                     })
                Check(page, store, route, name, wrong);
        }
        finally { store.Update(_ => original); }
        if (wrong.Count > 0) throw new InvalidOperationException("Settings lists: " + string.Join("; ", wrong));
        Console.WriteLine("PASS the wheel and the keys change nothing on a closed list of Settings");
    }

    private static void Check(SettingsSaveChecks.Page page, DesktopPreferencesStore store, string route, string name,
        List<string> wrong)
    {
        page.Open(route);
        var list = page.Find<ComboBox>(name);
        SubstituteSessionHost.WaitUntil(() => list.IsEffectivelyEnabled && list.Items.Count > 1, name + " has no choices.");
        list.SelectedIndex = 1;
        page.Flush();
        var scroll = page.Find<ScrollViewer>("SettingsScroll");
        list.BringIntoView();
        // Focus brings the list into view too and would scroll twice as far before the first scroll is laid out.
        page.Flush();
        list.Focus();
        page.Flush();
        var stored = store.Read().Preferences;

        void Unchanged(string after)
        {
            page.Flush();
            if (list.SelectedIndex != 1 || store.Read().Preferences != stored)
                wrong.Add($"{name}: {after} changed the value to {list.SelectedIndex}");
            if (list.SelectedIndex != 1) list.SelectedIndex = 1;
            page.Flush();
        }

        foreach (var delta in new[] { -1, 1 })
        {
            var before = scroll.Offset.Y;
            var room = delta < 0 ? scroll.Extent.Height - scroll.Viewport.Height - before : before;
            var point = list.TranslatePoint(new Point(list.Bounds.Width / 2, list.Bounds.Height / 2), page.Window)!.Value;
            page.Window.MouseWheel(point, new Vector(0, delta));
            Unchanged("wheel " + delta);
            if (room > 1 && Math.Abs(scroll.Offset.Y - before) < 1) wrong.Add($"{name}: wheel {delta} did not scroll the page");
            list.BringIntoView();
            page.Flush();
        }

        foreach (var (key, physical) in new[]
                 {
                     (Key.Down, PhysicalKey.ArrowDown), (Key.Up, PhysicalKey.ArrowUp)
                 })
        {
            list.Focus();
            page.Press(key, physical);
            if (!list.IsDropDownOpen) wrong.Add($"{name}: {key} did not open the list");
            Unchanged(key.ToString());
            list.IsDropDownOpen = false;
            page.Flush();
        }

        // Keys that could jump through the list do nothing while it is closed.
        foreach (var (key, physical) in new[]
                 {
                     (Key.Left, PhysicalKey.ArrowLeft), (Key.Right, PhysicalKey.ArrowRight), (Key.Home, PhysicalKey.Home),
                     (Key.End, PhysicalKey.End), (Key.PageUp, PhysicalKey.PageUp), (Key.PageDown, PhysicalKey.PageDown)
                 })
        {
            list.Focus();
            page.Press(key, physical);
            Unchanged(key.ToString());
            list.IsDropDownOpen = false;
            page.Flush();
        }

        // Typing the first letter of another choice must not pick it either.
        list.Focus();
        page.Window.KeyTextInput(list.Items.Cast<string>().First()[..1]);
        Unchanged("typing");
        list.IsDropDownOpen = false;
        list.IsDropDownOpen = false;

        // An open list still chooses by keyboard. Up leaves the second choice also when it is the last one.
        list.Focus();
        page.Press(Key.Down, PhysicalKey.ArrowDown);
        page.Press(Key.Up, PhysicalKey.ArrowUp);
        page.Press(Key.Enter, PhysicalKey.Enter);
        if (list.IsDropDownOpen || list.SelectedIndex == 1) wrong.Add(name + ": the keyboard cannot choose");
        store.Update(_ => DesktopPreferences.Default);
    }
}
