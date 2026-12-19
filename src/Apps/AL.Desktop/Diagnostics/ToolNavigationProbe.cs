using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace AL.Desktop;

internal static class ToolNavigationProbe
{
    internal static async Task CheckAsync(TerminalWindow window, string outputDirectory, TimeSpan budget)
    {
        var controller = window.Controller;
        var writer = controller.ActiveWriter ?? throw new InvalidOperationException("No writer before tool navigation.");
        window.UpdateLayout();
        var grid = window.Terminal.GridSize;
        var tabs = window.CaptureMainWindow()?.Tabs.Length;
        var sessions = controller.Sessions.Select(s => s.Id).ToHashSet();
        using var timeout = new CancellationTokenSource(budget);
        T Named<T>(string name) where T : Control => window.GetVisualDescendants().OfType<T>()
            .SingleOrDefault(item => item.Name == name) ?? throw new InvalidOperationException($"Missing tool control {name}");
        void Click(string name)
        {
            Named<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            window.UpdateLayout();
        }
        void Send(Key key, KeyModifiers modifiers)
        {
            var target = window.FocusManager?.GetFocusedElement() as Control ?? window.Terminal;
            target.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers });
            window.UpdateLayout();
        }
        async Task Ready(Func<bool> ready, string checkpoint)
        {
            try { while (!ready()) await Task.Delay(20, timeout.Token); }
            catch (OperationCanceledException)
            {
                var layout = window.GetVisualDescendants().OfType<TextBlock>()
                    .FirstOrDefault(block => block.Name == "LayoutPreview");
                throw new TimeoutException($"Tool navigation: {checkpoint}. Layout={layout?.Text}, status={controller.Message}");
            }
        }
        void CheckOwner(string checkpoint)
        {
            if (controller.ActiveWriter != writer || window.Terminal.GridSize != grid ||
                window.CaptureMainWindow()?.Tabs.Length != tabs ||
                !sessions.SetEquals(controller.Sessions.Select(s => s.Id)))
                throw new InvalidOperationException($"Changed at {checkpoint}: writer={writer} -> {controller.ActiveWriter}, " +
                    $"size={grid} -> {window.Terminal.GridSize}, tabs={tabs} -> {window.CaptureMainWindow()?.Tabs.Length}, " +
                    $"sessions={sessions.Count} -> {controller.Sessions.Count}, status={controller.Message}.");
        }
        void Shot(string name)
        {
            window.UpdateLayout();
            PreviewProbe.Capture(window, Path.Combine(outputDirectory, name + ".png"));
        }
        await Ready(() => controller.Frame is { } current && (current.Columns, current.Rows) == grid,
            "terminal geometry after resource tools");
        var host = Named<WorkspaceToolHost>("WorkspaceToolHost");
        void Open(string name)
        {
            Click("ToggleSessionOverview");
            Click("Overview" + name);
            Click("ToggleSessionOverview");
            if (host.Current != name) throw new InvalidOperationException($"Failed to open {name}");
            CheckOwner(name);
        }
        Open("Settings");
        Open("Settings");
        if (host.Opened.Count != 1) throw new InvalidOperationException("Duplicate Settings tab.");
        Shot("settings");
        Send(Key.Escape, KeyModifiers.None);
        if (host.IsVisible || !host.Opened.Contains("Settings") || !window.Terminal.IsFocused)
            throw new InvalidOperationException("Escape should return to the shell while keeping the tool tab.");
        Click("ToolTabSettings");
        Click("SettingsSwatchMidnight");
        if (window.Terminal.ColorTheme.Name != "Midnight")
            throw new InvalidOperationException("Settings theme did not reach the existing terminal.");
        Click("SettingsSwatchCarbon");
        if (window.Terminal.ColorTheme.Name != "Carbon")
            throw new InvalidOperationException("Settings did not restore Carbon.");
        await window.Terminal.DispatchInputAsync("echo V6-LEAK\r");
        Open("Layouts");
        var nameBox = Named<TextBox>("LayoutName");
        nameBox.Text = "V6 active layout";
        await Ready(() => Named<Button>("SaveLayout").IsEnabled, "named save");
        Click("SaveLayout");
        await Ready(() => Named<TextBlock>("LayoutPreview").Text?.Contains("V6 active layout") == true, "saved layout preview");
        await Ready(() => Named<Button>("RestorePane").Content is "Open pane 1 · PowerShell 7" or "Open pane 1 · PowerShell",
            "readable saved PowerShell profile");
        Shot("layouts");
        Open("Sessions");
        await Ready(() => host.Current == "Sessions" && Named<Button>("RenameFullSession").IsEnabled, "session catalog");
        var sessionName = Named<TextBox>("FullSessionName");
        sessionName.Text = "AL Development";
        Click("RenameFullSession");
        await Ready(() => Named<ListBox>("FullSessionList").SelectedItem is AL.Workspaces.WorkspaceCatalogEntry
            { Name: "AL Development" } && Named<Button>("FullSessionHistory").IsEnabled, "rename session");
        Shot("sessions");
        Click("FullSessionHistory");
        await Ready(() => host.Current == "Layouts" && Named<TextBlock>("LayoutPreview").Text?.Contains("V6 active layout") == true,
            "session history shows its own saved layout");
        Click("CloseToolSessions");

        var lifetime = (IClassicDesktopStyleApplicationLifetime)Application.Current!.ApplicationLifetime!;
        var prior = lifetime.Windows.ToHashSet();
        foreach (var action in new[] { "RestorePane", "RestoreLayout" })
        {
            await Ready(() => Named<Button>(action).IsEffectivelyEnabled, action + " enabled");
            Click(action);
            TerminalWindow? restored = null;
            try
            {
                await Ready(() => (restored = lifetime.Windows.OfType<TerminalWindow>()
                    .SingleOrDefault(w => !prior.Contains(w))) is not null, action + " window");
                await Ready(() => restored!.GetVisualDescendants().OfType<WorkspacePaneView>().Any(pane =>
                    pane.Controller.Current is { CanWrite: false } session && session.Id == writer.Id &&
                    session.ProcessId == controller.Current?.ProcessId), action + " attached observer");
                await Ready(() => Named<Button>("RestoreLayout").IsEnabled, action + " completed");
                CheckOwner(action);
            }
            finally
            {
                restored?.Close();
            }
            await Ready(() => lifetime.Windows.All(prior.Contains), action + " closed");
            window.Activate();
        }
        Open("Resources");
        CheckOwner("Resources");
        Send(Key.Tab, KeyModifiers.Control | KeyModifiers.Shift);
        if (host.Current != "Layouts") throw new InvalidOperationException("Reverse tab navigation failed.");
        Send(Key.Tab, KeyModifiers.Control);
        if (host.Current != "Resources") throw new InvalidOperationException("Forward tab navigation failed.");
        Send(Key.W, KeyModifiers.Control | KeyModifiers.Shift);
        if (host.IsVisible || host.Opened.Contains("Resources")) throw new InvalidOperationException("Tool close detached the wrong tab.");
        Click("CloseToolLayouts");
        Click("CloseToolSettings");
        await Ready(() => window.Terminal.IsFocused, "focus restored");
        CheckOwner("return");
        await DesktopProbe.DrawAsync(window.Terminal, f => f.Runs.Any(r => r.Text.Contains("V6-AFTER-TOOLS")),
            () => window.Terminal.DispatchInputAsync("Write-Output ('V6-' + 'AFTER-TOOLS')\r"), budget);
        if (controller.Frame!.Runs.Any(r => r.Text.Contains("V6-LEAK", StringComparison.Ordinal)))
            throw new InvalidOperationException("An inactive terminal accepted tool input.");
    }
}
