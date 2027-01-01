using Avalonia;
using Avalonia.Automation;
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
        var controller = window.ActiveController;
        var writer = controller.ActiveWriter ?? throw new InvalidOperationException("No writer before tool navigation.");
        window.UpdateLayout();
        var grid = window.Terminal.GridSize;
        var tabs = window.CaptureMainWindow()?.Tabs.Length;
        var sessions = window.Controller.Sessions.Select(s => s.Id).ToHashSet();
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
                var page = window.GetVisualDescendants().OfType<SessionDetailView>().FirstOrDefault()?.GetVisualDescendants()
                    .OfType<TextBlock>().Where(block => block.IsEffectivelyVisible).Select(block => block.Text);
                throw new TimeoutException($"Tool navigation: {checkpoint}. Layout={layout?.Text}, " +
                    $"status={controller.Message}, page={string.Join(" | ", page ?? [])}");
            }
        }
        void CheckOwner(string checkpoint)
        {
            if (controller.ActiveWriter != writer || window.Terminal.GridSize != grid ||
                window.CaptureMainWindow()?.Tabs.Length != tabs ||
                !sessions.SetEquals(window.Controller.Sessions.Select(s => s.Id)))
                throw new InvalidOperationException($"Changed at {checkpoint}: writer={writer} -> {controller.ActiveWriter}, " +
                    $"size={grid} -> {window.Terminal.GridSize}, tabs={tabs} -> {window.CaptureMainWindow()?.Tabs.Length}, " +
                    $"sessions={sessions.Count} -> {window.Controller.Sessions.Count}, status={controller.Message}.");
        }
        void Shot(string name)
        {
            window.UpdateLayout();
            PreviewSteps.Capture(window, Path.Combine(outputDirectory, name + ".png"));
        }
        await Ready(() => controller.Frame is { } current && (current.Columns, current.Rows) == grid,
            "terminal geometry after resource tools");
        var host = Named<WorkspaceToolHost>("WorkspaceToolHost");
        void Open(string name)
        {
            if (!host.IsVisible) Click("ToggleAlHome");
            Click("ToolTab" + name);
            if (host.Current != name) throw new InvalidOperationException($"Failed to open {name}");
            CheckOwner(name);
        }
        Open("Settings");
        Open("Settings");
        if (host.GetVisualDescendants().OfType<Button>().Count(button => button.Name == "ToolTabSettings") != 1)
            throw new InvalidOperationException("Duplicate Settings page.");
        Shot("settings");
        Send(Key.Escape, KeyModifiers.None);
        if (host.IsVisible || !window.Terminal.IsFocused)
            throw new InvalidOperationException("Escape should return to the shell.");
        Click("ToggleAlHome");
        if (host.Current != WorkspaceToolHost.HomePage) throw new InvalidOperationException("AL did not open Home.");
        Click("ToolTabSettings");
        Click("SettingsSwatchMidnight");
        await Ready(() => window.Terminal.ColorTheme.Name == "Midnight", "apply Midnight to the existing terminal");
        if (window.Terminal.ColorTheme.Name != "Midnight")
            throw new InvalidOperationException("Settings theme did not reach the existing terminal.");
        Click("SettingsSwatchCarbon");
        await Ready(() => window.Terminal.ColorTheme.Name == "Carbon", "restore Carbon");
        if (window.Terminal.ColorTheme.Name != "Carbon")
            throw new InvalidOperationException("Settings did not restore Carbon.");
        await window.Terminal.DispatchInputAsync("echo V6-LEAK\r");
        Open("Sessions");
        await Ready(() => host.Current == "Sessions" && Named<Button>("RenameFullSession").IsEffectivelyEnabled &&
            Named<Button>("SaveLayout").IsEffectivelyEnabled, "session page");
        Click("RenameFullSession");
        var sessionName = Named<TextBox>("FullSessionName");
        sessionName.Text = "AL Development";
        sessionName.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        await Ready(() => Named<TextBlock>("SessionHeading").Text == "AL Development", "rename session");
        Click("SaveLayout");
        await Ready(() => window.GetVisualDescendants().OfType<TextBox>().Any(box => box.Name == "WorkspaceSnapshotName"),
            "layout name dialog");
        Named<TextBox>("WorkspaceSnapshotName").Text = "V6 active layout";
        await Ready(() => Named<Button>("SaveWorkspaceSnapshot").IsEffectivelyEnabled, "named save");
        Click("SaveWorkspaceSnapshot");
        await Ready(() => Named<TextBlock>("LayoutPreview").Text?.Contains("V6 active layout") == true, "saved layout preview");
        await Ready(() => AutomationProperties.GetName(Named<Button>("RestorePane")) is "Open pane 1 · PowerShell 7" or "Open pane 1 · PowerShell",
            "readable saved PowerShell profile");
        Shot("sessions");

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
                await Ready(() => restored!.GetVisualDescendants().OfType<Pane>().Any(pane =>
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
        Click("ToolTabSessions");
        if (host.Current != "Sessions") throw new InvalidOperationException("Home page navigation failed.");
        Click("HomeReturnToTerminal");
        await Ready(() => window.Terminal.IsFocused, "focus restored");
        CheckOwner("return");
        await DesktopProbe.DrawAsync(window.Terminal, f => f.Runs.Any(r => r.Text.Contains("V6-AFTER-TOOLS")),
            () => window.Terminal.DispatchInputAsync("Write-Output ('V6-' + 'AFTER-TOOLS')\r"), budget);
        if (controller.Frame!.Runs.Any(r => r.Text.Contains("V6-LEAK", StringComparison.Ordinal)))
            throw new InvalidOperationException("An inactive terminal accepted tool input.");
    }
}
