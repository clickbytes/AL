using AL.Commands;
using AL.Session.Contracts;
using AL.Workspaces;
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using static AL.Desktop.PreviewSteps;

namespace AL.Desktop;

internal static class PreviewConsole
{
    internal static async Task CheckAlcAsync(TerminalWindow window, TimeSpan budget)
    {
        const string font = CapabilityRegistry.FontSize;
        const string theme = CapabilityRegistry.Theme;
        const string split = CapabilityRegistry.SplitView;
        const KeyModifiers chord = KeyModifiers.Control | KeyModifiers.Shift;
        var terminal = window.Terminal;
        var controller = window.ActiveController;
        var first = controller.Current ?? throw new InvalidOperationException("Commands test has no active session.");
        var initial = terminal.TerminalFontSize;
        var commands = OpenCommands(window);
        await PreviewCommandAsync(commands, $"{font} = 16", $"Set {font} to 16", true, budget);
        if (terminal.TerminalFontSize != initial)
            throw new InvalidOperationException("ALC preview changed the terminal font.");
        Click(Named<Button>(commands, "ExecuteCommand"));
        await WaitAsync(() => terminal.TerminalFontSize == 16, budget);
        await ReadStyleAsync(commands, font, "16", budget);

        await PreviewCommandAsync(commands, "key ALC INVALID", "Unknown command.", false, budget);
        Click(Named<Button>(commands, "ExecuteCommand"));
        if (Named<TextBlock>(commands, "CommandsOutput").Text != "Unknown command.")
            throw new InvalidOperationException("Invalid ALC input reached execution.");
        var historyInput = Named<TextBox>(commands, "CommandsInput");
        historyInput.Focus();
        await WaitAsync(() => historyInput.IsFocused, budget);
        historyInput.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Up });
        await WaitAsync(() => historyInput.Text == font, budget);
        if (Named<Button>(commands, "ExecuteCommand").IsEnabled)
            throw new InvalidOperationException("History recall enabled execution without a preview.");
        Click(Named<Button>(commands, "ClearCommandsHistory"));
        await WaitAsync(() => Named<TextBlock>(commands, "CommandsOutput").Text == "Command history cleared.", budget);
        historyInput.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Up });
        if (historyInput.Text != font)
            throw new InvalidOperationException("Cleared history changed the current draft.");
        commands.Dismiss();

        Press(window, Key.P, chord);
        var palette = window.GetVisualDescendants().OfType<CommandPalette>().Single();
        var search = palette.GetVisualDescendants().OfType<TextBox>().Single();
        search.Text = "Text size 18";
        await Task.Delay(100);
        search.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        await WaitAsync(() => !palette.IsVisible && terminal.TerminalFontSize == 18, budget);
        commands = OpenCommands(window);
        await ReadStyleAsync(commands, font, "18", budget);
        await RunCommandAsync(commands, $"{theme} = \"Midnight\"", $"Set {theme} to Midnight", $"{theme} = \"Midnight\"", budget);
        await ReadStyleAsync(commands, theme, "\"Midnight\"", budget);
        if (terminal.ColorTheme != TerminalTheme.All.Single(item => item.Name == "Midnight"))
            throw new InvalidOperationException("ALC theme write did not update the terminal.");
        commands.Dismiss();

        var firstScreen = ShownScreen(window);
        Press(window, Key.T, chord);
        await WaitAsync(() => window.ActiveController.CanWrite && window.ActiveController.Current?.Id != first.Id, budget);
        var added = window.ActiveController;
        var second = added.Current!;
        try
        {
            commands = OpenCommands(window);
            await ReadStyleAsync(commands, font, CapabilityRegistry.DefaultFontSize.ToString(), budget);
            await ReadStyleAsync(commands, theme, "\"Midnight\"", budget);
            commands.Dismiss();
        }
        finally
        {
            await added.CloseAsync(second.Id, second.Epoch);
            Click(Named<Button>(window, firstScreen));
        }
        await WaitAsync(() => window.ActiveController == controller && controller.CanWrite &&
            controller.Current?.Id == first.Id, budget);
        commands = OpenCommands(window);
        await ReadStyleAsync(commands, font, "18", budget);
        await RunCommandAsync(commands, split, $"Run {split}", "Read-only split opened.", budget);
        commands.Dismiss();

        var observer = window.GetVisualDescendants().OfType<TerminalView>().Single(view => view != terminal);
        if (!observer.IsEffectivelyVisible || observer.CanWrite || observer.Focusable || observer.IsHitTestVisible)
            throw new InvalidOperationException("ALC split did not expose a read-only terminal.");
        await observer.DispatchInputAsync("key READ ONLY SPLIT\r");
        using var timeout = new CancellationTokenSource(budget);
        TaskCompletionSource mirrored = new(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnMirrorDraw(TerminalFrame frame)
        {
            if (frame.Runs.Any(run => run.Text.Contains("KEY ACK ALC WRITER", StringComparison.Ordinal)))
                mirrored.TrySetResult();
        }
        observer.Drawn += OnMirrorDraw;
        try
        {
            await DesktopProbe.DrawAsync(terminal, frame => frame.Runs.Any(run => run.Text.Contains("KEY ACK ALC WRITER")),
                () => terminal.DispatchInputAsync("key ALC WRITER\r"), budget);
            await mirrored.Task.WaitAsync(timeout.Token);
            if (controller.Frame!.Runs.Any(run => run.Text.Contains("ALC INVALID", StringComparison.Ordinal) ||
                run.Text.Contains("READ ONLY SPLIT", StringComparison.Ordinal)))
                throw new InvalidOperationException("Rejected ALC or read-only input was forwarded to the PTY.");
        }
        finally { observer.Drawn -= OnMirrorDraw; }
        commands = OpenCommands(window);
        await RunCommandAsync(commands, split, $"Run {split}", "Read-only split closed.", budget);
        commands.Dismiss();
    }

    internal static async Task CheckResourcesAsync(TerminalWindow window, TimeSpan budget)
    {
        const string cap = CapabilityRegistry.CpuLimit;
        var controller = window.ActiveController;
        var session = controller.Current ?? throw new InvalidOperationException("Resource probe requires a session.");
        using var timeout = new CancellationTokenSource(budget);
        var original = await controller.ReadResourcesAsync(session.Id, null, null, timeout.Token);
        ProbeLimits.RequireNone(original);
        await ProbeLimits.GiveAsync(controller, budget);
        await DesktopProbe.DrawAsync(window.Terminal, f => f.Runs.Any(r => r.Text.Contains("LOAD READY cpu=")),
            () => window.Terminal.DispatchInputAsync("load\r"), budget);
        var commands = OpenCommands(window);
        await ReadStyleAsync(commands, cap, "500", budget);
        await RunCommandAsync(commands, $"{cap} = 350", $"Set {cap} to 350", $"{cap} = 350", budget);
        await ReadStyleAsync(commands, cap, "350", budget);
        commands.Dismiss();

        await using var observer = await Connection.OpenAsync(timeout.Token);
        var watched = await observer.AttachAsync(session.Id, timeout.Token);
        if (watched.CanWrite) throw new InvalidOperationException("Unexpected resource writer.");
        try
        {
            await observer.SetLimitsAsync(session.Id, watched.Epoch, TerminalJobLimits.Economical, timeout.Token);
            throw new InvalidOperationException("Observer changed the CPU limit.");
        }
        catch (InvalidOperationException failure) when (failure.Message == SessionErrorCodes.Observer) { }

        var beforeDetach = await observer.ReadResourcesAsync(session.Id, timeout.Token);
        await controller.DetachAsync();
        var detached = await observer.ReadResourcesAsync(session.Id, timeout.Token);
        if (detached.LocalCpuBasisPoints.Value != 350 || detached.RequestedCpuBasisPoints.Value != 350 ||
            detached.TotalCpuTime100ns.Value is not long total || original.TotalCpuTime100ns.Value is not long initial ||
            total < initial || beforeDetach.LocalCpuBasisPoints.Value != 350)
            throw new InvalidOperationException("The job configuration did not survive detach.");

        await controller.AttachAsync(session.Id, keepTabs: true);
        await controller.TakeAsync();
        await WaitAsync(() => controller.CanWrite, budget);
        commands = OpenCommands(window);
        await RunCommandAsync(commands, $"{cap} = 500", $"Set {cap} to 500", $"{cap} = 500", budget);
        const string inspect = CapabilityRegistry.InspectResources;
        await PreviewCommandAsync(commands, inspect, $"Run {inspect}", true, budget);
        Click(Named<Button>(commands, "ExecuteCommand"));
        await WaitAsync(() => Named<TextBlock>(commands, "CommandsOutput").Text == "Resource inspector opened.", budget);
        window.UpdateLayout();
        await WaitAsync(() => Named<TextBlock>(window, "InspectorResourceSummary").Text == "Use at most 5 % of the processor", budget);
        await RunCommandAsync(commands, $"{cap} = 350", $"Set {cap} to 350", $"{cap} = 350", budget);
        await WaitAsync(() => Named<TextBlock>(window, "InspectorResourceSummary").Text == "Use at most 3.5 % of the processor", budget);
        await RunCommandAsync(commands, $"{cap} = 500", $"Set {cap} to 500", $"{cap} = 500", budget);
        await WaitAsync(() => Named<TextBlock>(window, "InspectorResourceSummary").Text == "Use at most 5 % of the processor", budget);
        Click(Named<Button>(window, "ToggleInspector"));
        commands.Dismiss();
    }

    internal static async Task CheckThemesAsync(TerminalWindow window, TimeSpan budget)
    {
        var controller = window.ActiveController;
        var terminal = window.Terminal;
        var original = terminal.ColorTheme;
        var writer = controller.Current ?? throw new InvalidOperationException("No active session.");
        var generation = controller.Generation;
        using var timeout = new CancellationTokenSource(budget);
        await using var observer = await Connection.OpenAsync(timeout.Token);
        var watched = await observer.AttachAsync(writer.Id, timeout.Token);
        if (observer.Generation != generation || watched.CanWrite)
            throw new InvalidOperationException("Second client did not attach as an observer.");

        async Task<Control> OpenAsync()
        {
            terminal.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.P,
                KeyModifiers = KeyModifiers.Control | KeyModifiers.Shift });
            var palette = window.GetVisualDescendants().OfType<CommandPalette>().Single();
            var search = palette.GetVisualDescendants().OfType<TextBox>().Single();
            search.Text = "change theme";
            await Task.Delay(100, timeout.Token);
            search.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
            var host = window.GetVisualDescendants().OfType<WorkspaceToolHost>().Single();
            while (host.Current != "Settings") await Task.Delay(30, timeout.Token);
            return host;
        }

        async Task ClickAsync(Control page, string name)
        {
            while (true)
            {
                if (page.GetVisualDescendants().OfType<Button>().FirstOrDefault(button => button.Name == name && button.IsEffectivelyVisible && button.IsEffectivelyEnabled) is { } button)
                {
                    button.RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
                    return;
                }
                if (timeout.IsCancellationRequested)
                    throw new TimeoutException($"Settings action {name} did not become available.");
                await Task.Delay(20);
            }
        }

        void CheckWriter()
        {
            if (controller.Generation != generation || !controller.CanWrite ||
                controller.Current?.Id != writer.Id || controller.Current.Epoch != writer.Epoch)
                throw new InvalidOperationException("Theme selection changed the session or its writer.");
        }

        async Task ChooseAsync(Control page, TerminalTheme theme)
        {
            await ClickAsync(page, "SettingsSwatch" + theme.Name);
            while (terminal.ColorTheme != theme) await Task.Delay(30, timeout.Token);
            CheckWriter();
        }

        // A theme tile is saved for every window, so the stored theme is put back also after a failure.
        var stored = DesktopPreferencesStore.Open().Read().Preferences.Theme;
        try
        {
            var settings = await OpenAsync();
            foreach (var theme in TerminalTheme.All) await ChooseAsync(settings, theme);
            await ChooseAsync(settings, TerminalTheme.All[2]);
            await ClickAsync(settings, "HomeReturnToTerminal");
            var commands = OpenCommands(window);
            await ReadStyleAsync(commands, CapabilityRegistry.Theme, $"\"{TerminalTheme.All[2].Name}\"", budget);
            commands.Dismiss();
            CheckWriter();
            // The window shows the earlier theme again for the later checks and the picture.
            await ChooseAsync(await OpenAsync(), original);
            await ClickAsync(settings, "HomeReturnToTerminal");
            var result = await observer.ReadAsync(writer.Id, -1, timeout.Token);
            if (result.Session.CanWrite || result.Session.Epoch != writer.Epoch)
                throw new InvalidOperationException("Theme selection affected the observer.");
            await DesktopProbe.DrawAsync(terminal, f => f.Runs.Any(r => r.Text.Contains("KEY ACK THEME PROBE")),
                () => terminal.DispatchInputAsync("key THEME PROBE\r"), budget);
        }
        finally { DesktopPreferencesStore.Open().Update(current => current with { Theme = stored }); }
    }
}
