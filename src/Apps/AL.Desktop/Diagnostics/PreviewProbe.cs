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

namespace AL.Desktop;

internal static class PreviewProbe
{
    internal static Window Window(IClassicDesktopStyleApplicationLifetime lifetime, string path)
    {
        lifetime.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var window = new TerminalWindow(diagnostic: true) { ShowActivated = false, ShowInTaskbar = false };
        int exitCode = 1;
        window.Closed += (_, _) => lifetime.Shutdown(exitCode);
        window.Opened += async (_, _) =>
        {
            var controller = window.Controller;
            var terminal = window.Terminal;
            SessionInfo? session = null;
            try
            {
                if (!Guid.TryParse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE"), out var instance)
                    || instance == Guid.Empty || !File.Exists(Path.Combine(AppContext.BaseDirectory, "AL.SessionProbe.exe"))
                    || !File.Exists(Path.Combine(AppContext.BaseDirectory, "TerminalFixture.exe"))) return;
                await controller.StartAsync();
                if (!controller.Connected || controller.Sessions.Count != 0) return;
                // For one step. It only ends a step that hangs: a busy computer can take many seconds to start a program.
                var budget = TimeSpan.FromSeconds(60);
                await CheckWindowLifecycleAsync(path, budget);
                await DesktopProbe.DrawAsync(terminal, f => f.Runs.Any(r => r.Text.Contains('>')), async () =>
                {
                    await controller.CreateAsync("cmd", terminal.GridSize);
                    session = controller.Current;
                }, budget);
                if (session is not { CanWrite: true }) return;
                await DesktopProbe.DrawAsync(terminal, f => f.Runs.Any(r => r.Text.Contains("FIXTURE READY", StringComparison.Ordinal)),
                    () => terminal.DispatchInputAsync(".\\TerminalFixture.exe A\r"), budget);
                await DesktopProbe.DrawAsync(terminal, f => f.Alternate && f.Runs.Any(r => r.Text.Contains("ready", StringComparison.Ordinal)),
                    () => terminal.DispatchInputAsync("preview\r"), budget);
                await CheckWorkspaceAsync(window, session.Id, budget);
                await CheckAlcAsync(window, budget);
                await CheckResourcesAsync(window, budget);
                await CheckThemesAsync(window, budget);
                // Only render this test window's control tree, never the desktop or other apps.
                if (controller.Frame is not { Alternate: true }) return;
                Capture(window, path);
                exitCode = 0;
            }
            catch (Exception exception)
            {
                try
                {
                    using var failure = new FileStream(path + ".error.txt", FileMode.CreateNew);
                    using var writer = new StreamWriter(failure);
                    writer.WriteLine(exception);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
                exitCode = 1;
            }
            finally
            {
                if (session is not null && controller.Current is { CanWrite: true } active && active.Id == session.Id)
                    await controller.CloseAsync(active.Id, active.Epoch);
                window.Close();
            }
        };
        return window;
    }

    private static void Press(TerminalWindow window, Key key, KeyModifiers modifiers = KeyModifiers.None) =>
        window.Terminal.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers });

    private static T Named<T>(Control parent, string name) where T : Control =>
        parent.GetVisualDescendants().OfType<T>().SingleOrDefault(control => control.Name == name)
            ?? throw new InvalidOperationException($"Missing {typeof(T).Name} {name} under {parent.Name}.");

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    internal static void Capture(Window window, string path)
    {
        using var bitmap = new RenderTargetBitmap(new PixelSize((int)window.Bounds.Width, (int)window.Bounds.Height),
            new Vector(96, 96));
        bitmap.Render(window);
        using var output = new FileStream(path, FileMode.CreateNew);
        bitmap.Save(output);
    }

    private static async Task CheckWindowLifecycleAsync(string previewPath, TimeSpan budget)
    {
        var window = new TerminalWindow { ShowInTaskbar = false };
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        window.Closed += (_, _) => closed.TrySetResult();
        window.Show();
        var controller = window.Controller;
        var terminal = window.Terminal;
        SessionInfo? shell = null;
        async Task Ready(Func<bool> predicate, string stage)
        {
            try { await WaitAsync(predicate, budget); }
            catch (OperationCanceledException) { throw new TimeoutException($"G1 {stage}"); }
        }

        // The page is in the window only while it is shown.
        bool HomeShown() => window.GetVisualDescendants().Any(control =>
            control is Button { Name: "HomeNewTerminal", IsEffectivelyVisible: true });

        bool Target(string expected)
        {
            var label = Named<TextBlock>(window, "WorkspaceInputTarget");
            return expected switch
            {
                "No session" => label.Text == WorkspaceToolHost.HomePage,
                // The bar says nothing while keys go to a terminal.
                "Terminal" => controller.Current is not null && !label.IsVisible,
                _ => label.Text == expected
            };
        }
        static bool Output(TerminalFrame frame, string expected) => frame.Runs.GroupBy(run => run.Row).Any(row =>
            string.Concat(row.OrderBy(run => run.Column).Select(run => run.Text)).Trim() == expected);

        try
        {
            await Ready(() => controller.Connected && Named<Button>(window, "NewTerminalTab").IsEffectivelyEnabled &&
                HomeShown(),
                "native window and host ready");
            if (window.WindowState != WindowState.Maximized || controller.Sessions.Count != 0 ||
                terminal.CanWrite || !Target("No session"))
                throw new InvalidOperationException("G1 maximized empty workspace opened with the wrong input target.");
            foreach (var name in new[] { "WorkspaceChrome", "WorkspaceStatusBar", "NewTabOptions", "HomeNewTerminal" })
                if (!Named<Control>(window, name).IsEffectivelyVisible)
                    throw new InvalidOperationException($"G1 empty workspace does not show {name}.");
            var outputDirectory = Path.GetDirectoryName(Path.GetFullPath(previewPath))!;
            Capture(window, Path.Combine(outputDirectory, "g1-first-run.png"));
            Press(window, Key.F11);
            await Ready(() => window.WindowState == WindowState.FullScreen, "F11 enters full screen");
            Press(window, Key.F11);
            await Ready(() => window.WindowState == WindowState.Maximized, "F11 restores maximized state");

            var preferred = WorkspaceTabs.Preferred(controller.Shells);
            if (preferred is not ("pwsh" or "powershell"))
                throw new InvalidOperationException("G1 needs an installed default PowerShell profile.");
            await DesktopProbe.DrawAsync(terminal, frame => frame.Runs.Any(run => run.Text.Contains('>')), () =>
            {
                Click(Named<Button>(window, "NewTerminalTab"));
                return Task.CompletedTask;
            }, budget);
            shell = controller.Current;
            if (shell is not { CanWrite: true } created || created.Shell != preferred ||
                HomeShown() || !Target("Terminal"))
                throw new InvalidOperationException("G1 PowerShell writer opened with the wrong input target.");
            using var process = Process.GetProcessById(created.ProcessId);
            _ = process.Handle;
            await DesktopProbe.DrawAsync(terminal, frame => Output(frame, "G1-REAL-POWERSHELL-Żółć"), () =>
            {
                terminal.RaiseEvent(new TextInputEventArgs
                {
                    RoutedEvent = InputElement.TextInputEvent,
                    Text = "Set-Location -LiteralPath $env:SystemRoot; Clear-Host; Write-Output ('G1-' + 'REAL-POWERSHELL-Żółć')"
                });
                Press(window, Key.Enter);
                return Task.CompletedTask;
            }, budget);
            Capture(window, Path.Combine(outputDirectory, "g1-focused.png"));
            await ProbeLimits.GiveAsync(controller, budget);
            await CheckEditorsAsync(window, outputDirectory, budget);
            await CheckResourceToolsAsync(window, outputDirectory, budget);
            await ToolNavigationProbe.CheckAsync(window, outputDirectory, budget);

            var before = controller.Frame ?? throw new InvalidOperationException("G1 PowerShell frame missing.");
            window.WindowState = WindowState.Normal;
            window.Width = 760;
            window.Height = 470;
            await Ready(() => controller.Frame is { } frame && (frame.Columns, frame.Rows) == terminal.GridSize &&
                (frame.Columns != before.Columns || frame.Rows != before.Rows), "native resize reaches the PTY");

            await CheckDockWidthsAsync(window, budget);
            // A running program makes the close ask. An idle shell would end without a question.
            await KeepBusyAsync(controller, terminal, created.Id, budget);
            Press(window, Key.W, KeyModifiers.Control | KeyModifiers.Shift);
            await Ready(() => AlDialogHost.For(window).Title == "Close pane?",
                "closing a busy terminal asks first");
            var closePrompt = AlDialogHost.For(window).Surface!;
            Click(closePrompt.GetVisualDescendants().OfType<Button>().Single(b =>
                WorkspaceButtonStyle.GetCaption(b.Content) == "Move to background"));
            await Ready(() => !controller.Busy && controller.Current is null && Target("No session"),
                "pane moves to background");
            if (process.HasExited || !controller.Sessions.Any(info => info.Id == created.Id &&
                info.ProcessId == created.ProcessId && !info.Exited))
                throw new InvalidOperationException("G1 move to background ended the shell.");

            Click(Named<Button>(window, "ToggleSessionOverview"));
            var overview = Named<ListBox>(window, "SessionOverviewList");
            await Ready(() => overview.IsEffectivelyVisible && overview.Items.OfType<SessionOverviewRow>()
                .Any(row => row.Id == created.Id && row.Pid == created.ProcessId), "open session overview");
            overview.SelectedItem = overview.Items.OfType<SessionOverviewRow>().Single(row => row.Id == created.Id);
            await Ready(() => overview.SelectedItem is SessionOverviewRow { Model.Place: "In background" } &&
                controller.Current is null, "selecting the terminal does not attach it");
            var dialogs = AlDialogHost.For(window);
            await Ready(() => overview.SelectedItem is SessionOverviewRow selected &&
                selected.Target.Session.Epoch > created.Epoch && window.GetVisualDescendants().OfType<Button>()
                    .Any(button => button.Name == $"OverviewShow_{created.Id:N}"), "detached row actions");
            Capture(window, Path.Combine(outputDirectory, "overview-detached.png"));
            var detachedEpoch = ((SessionOverviewRow)overview.SelectedItem!).Target.Session.Epoch;
            Click(Named<Button>(window, $"OverviewEnd_{created.Id:N}"));
            await Ready(() => dialogs.Title == "End terminal?", "confirm detached end");
            Press(window, Key.Escape);
            await Ready(() => !dialogs.IsOpen, "cancel detached end");
            await Task.Yield();
            await using (var check = await Connection.OpenAsync(CancellationToken.None))
            {
                if ((await check.ListAsync(CancellationToken.None)).Single(s => s.Id == created.Id).Epoch != detachedEpoch ||
                    process.HasExited || controller.Current is not null)
                    throw new InvalidOperationException("Cancellation changed the lease.");
            }
            Click(Named<Button>(window, $"OverviewShow_{created.Id:N}"));
            await Ready(() => !controller.Busy && controller.CanWrite && controller.Current?.Id == created.Id &&
                controller.Current.ProcessId == created.ProcessId && Target("Terminal"), "overview claims the vacant shell");
            await using var rival = await Connection.OpenAsync(CancellationToken.None);
            var watched = await rival.AttachAsync(created.Id, CancellationToken.None);
            await rival.TakeAsync(created.Id, watched.Epoch, CancellationToken.None);
            await Ready(() => !controller.Busy && controller.Current is { CanWrite: false } observer &&
                observer.Id == created.Id && observer.ProcessId == created.ProcessId && Target("Read-only"),
                "another writer makes the existing view read-only");
            Click(Named<Button>(window, "ToggleInspector"));
            await Ready(() => Named<TextBlock>(window, "InspectorResourceSummary").Text == "Use at most 5 % of the processor",
                "observer can read a session limit");
            if (Named<Slider>(window, "InspectorCpuLimit").IsEnabled || Named<Button>(window, "InspectorApplyCpu").IsEnabled)
                throw new InvalidOperationException("Observer can edit CPU.");
            window.UpdateLayout();
            Capture(window, Path.Combine(outputDirectory, "inspector-observer.png"));
            Click(Named<Button>(window, "ToggleInspector"));
            await Ready(() => overview.SelectedItem is SessionOverviewRow { Id: var id, Model.State: "Read-only" } &&
                id == created.Id, "overview retains selection and updates the row");
            Click(window.GetVisualDescendants().OfType<Button>().Single(button =>
                button.IsEffectivelyVisible && (Equals(button.Content, "Take control") ||
                    Avalonia.Automation.AutomationProperties.GetName(button) == "Take control")));
            await Ready(() => !controller.Busy && controller.CanWrite && Target("Terminal"), "reattached writer");
            // Ctrl+C ends the program that kept the terminal busy.
            await terminal.DispatchInputAsync("\u0003");
            await UntilIdleAsync(controller, created.Id, true, budget);
            await DesktopProbe.DrawAsync(terminal, frame => Output(frame, "G1-AFTER-REATTACH"),
                () => terminal.DispatchInputAsync("Write-Output ('G1-' + 'AFTER-REATTACH')\r"), budget);

            var activeSession = Named<Button>(window, $"FullSessionTab_{window.Workspace.Id:N}");
            if (!activeSession.IsEffectivelyVisible || !Named<Border>(window, "ScreenRow").IsEffectivelyVisible)
                throw new InvalidOperationException("A single screen must keep the session tab and the screen row.");
            terminal.RaiseEvent(new ContextRequestedEventArgs { RoutedEvent = Control.ContextRequestedEvent });
            var end = terminal.ContextMenu!.Items.OfType<MenuItem>()
                .Single(item => Equals(item.Header, "End terminal…"));
            if (!end.IsEnabled) throw new InvalidOperationException("End terminal disabled for current writer.");
            end.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            terminal.ContextMenu.Close();
            await Ready(() => AlDialogHost.For(window).Title == "End terminal?",
                "explicit end confirmation");
            var confirmation = AlDialogHost.For(window).Surface!;
            Click(confirmation.GetVisualDescendants().OfType<Button>().Single(button => WorkspaceButtonStyle.GetCaption(button.Content) == "End terminal"));
            await Ready(() => !controller.Busy && controller.Current is null && controller.Sessions.Count == 0 &&
                process.HasExited && Target("No session"), "confirmed end exits the PowerShell process");
            await CheckDetachedEndAsync(window, overview, budget);

        }
        finally
        {
            shell ??= controller.Sessions.SingleOrDefault();
            if (shell is not null && controller.Sessions.Any(info => info.Id == shell.Id))
            {
                if (controller.Current?.Id != shell.Id) await controller.AttachAsync(shell.Id);
                if (!controller.CanWrite) await controller.TakeAsync();
                if (controller.Current is { CanWrite: true } current && current.Id == shell.Id)
                    await controller.CloseAsync(current.Id, current.Epoch);
            }
            window.Close();
            await closed.Task.WaitAsync(budget);
        }
    }

    private static async Task CheckResourceToolsAsync(TerminalWindow window, string outputDirectory, TimeSpan budget)
    {
        var controller = window.Controller;
        var writer = controller.ActiveWriter ?? throw new InvalidOperationException("Missing resource writer.");
        var inspector = Named<Button>(window, "ToggleInspector");
        var overview = Named<Button>(window, "ToggleSessionOverview");
        void Shot(string name)
        {
            window.UpdateLayout();
            Capture(window, Path.Combine(outputDirectory, name + ".png"));
        }
        Click(inspector);
        window.UpdateLayout();
        var summary = Named<TextBlock>(window, "InspectorResourceSummary");
        await WaitAsync(() => summary.Text == "Use at most 5 % of the processor", budget);
        Shot("inspector");
        var slider = Named<Slider>(window, "InspectorCpuLimit");
        var apply = Named<Button>(window, "InspectorApplyCpu");
        if (!slider.IsEnabled) throw new InvalidOperationException("Writer cannot edit CPU.");
        slider.Value = 375;
        await WaitAsync(() => apply.IsEnabled, budget);
        Click(apply);
        await WaitAsync(() => summary.Text == "Use at most 3.75 % of the processor" && slider.IsEnabled, budget);
        slider.Value = 500;
        Click(apply);
        await WaitAsync(() => summary.Text == "Use at most 5 % of the processor" && slider.IsEnabled, budget);
        Click(inspector);
        Click(overview);
        window.UpdateLayout();
        Click(Named<Button>(window, "OverviewHostToggle"));
        Click(Named<Button>(window, "OverviewCapacity"));
        await WaitAsync(() => window.GetVisualDescendants().OfType<TextBlock>().Any(label =>
            label.Name == "OverviewDomainSummary" && label.IsEffectivelyVisible && label.Text?.Contains("terminals") == true), budget);
        Click(Named<Button>(window, "OverviewCapacity"));
        Click(Named<Button>(window, "OverviewHostToggle"));
        Shot("sidebar");
        Click(Named<Button>(window, "OverviewResources"));
        window.UpdateLayout();
        await WaitAsync(() => Named<TextBlock>(window, "ResourcesResourceSummary").Text == "Use at most 5 % of the processor", budget);
        Shot("resources");
        await window.Terminal.DispatchInputAsync("echo V5-HIDDEN-INPUT\r");
        Click(Named<Button>(window, "HomeReturnToTerminal"));
        Click(overview);
        await WaitAsync(() => window.Terminal.IsFocused && controller.Frame is { } current &&
            window.Terminal.GridSize == (current.Columns, current.Rows), budget);
        if (writer != controller.ActiveWriter || controller.Frame!.Runs.Any(r => r.Text.Contains("V5-HIDDEN-INPUT")))
            throw new InvalidOperationException("Resources changed the terminal owner or leaked input.");
    }

    private static async Task CheckDockWidthsAsync(TerminalWindow window, TimeSpan budget)
    {
        var sidebar = Named<Border>(window, "WorkspaceSidebar");
        var inspector = Named<Border>(window, "InspectorDock");
        Click(Named<Button>(window, "ToggleSessionOverview"));
        Click(Named<Button>(window, "ToggleInspector"));
        // The narrow dock overlays the pane. Just above the breakpoint the two
        // sidebars share space with the terminal, so the dock shrinks to its minimum.
        const int standard = WorkspaceDockSnapshot.DefaultWidth;
        const int minimum = WorkspaceDockSnapshot.MinimumWidth;
        foreach (var (width, expected) in new[] { (759, standard), (760, standard), (761, minimum),
            (1040, standard), (760, standard) })
        {
            window.Width = width;
            await WaitAsync(() => Math.Abs(window.Bounds.Width - width) < 1 &&
                sidebar.IsVisible == (width > 760) && inspector.IsVisible &&
                inspector.Bounds.Width == expected, budget);
            if (width > 760 && sidebar.Bounds.Width != 216)
                throw new InvalidOperationException("Unexpected sidebar width.");
        }
        Click(Named<Button>(window, "ToggleInspector"));
        Click(Named<Button>(window, "ToggleSessionOverview"));
        await WaitAsync(() => !sidebar.IsVisible && !inspector.IsVisible, budget);
    }

    private static async Task CheckEditorsAsync(TerminalWindow window, string outputDirectory, TimeSpan budget)
    {
        const KeyModifiers chord = KeyModifiers.Control | KeyModifiers.Shift;
        var grid = window.Terminal.GridSize;
        void Evidence(string file)
        {
            window.UpdateLayout();
            if (grid != window.Terminal.GridSize || window.Controller.Frame is not { } frame ||
                grid != (frame.Columns, frame.Rows))
                throw new InvalidOperationException($"Overlay resized PTY at {file}.");
            Capture(window, Path.Combine(outputDirectory, file + ".png"));
        }
        static void Send(Control control, Key key) =>
            control.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key });

        Press(window, Key.P, chord);
        var input = Named<TextBox>(window, "PaletteInput");
        var results = Named<ListBox>(window, "PaletteResults");
        await WaitAsync(() => input.IsFocused && results.ItemCount > 10, budget);
        Evidence("palette");
        for (var i = 0; i < 10; i++) Send(input, Key.Down);
        var commandRows = results.Items.OfType<ListBoxItem>().Where(row => row.Name == "PaletteResult").ToList();
        if (commandRows.IndexOf((ListBoxItem)results.SelectedItem!) != 10) throw new InvalidOperationException("Palette cannot reach row 11.");
        input.Text = "rename session";
        await WaitAsync(() => results.Items.OfType<ListBoxItem>().Any(row =>
            row.GetVisualDescendants().OfType<TextBlock>().Any(label =>
                label.Name == "PaletteResultTitle" && label.Text == "Rename session…") &&
            row.GetVisualDescendants().OfType<Border>().Any(badge =>
                badge.Name == "PaletteResultCategory" && badge.Child is TextBlock { Text: "Session" }) &&
            row.GetVisualDescendants().OfType<TextBlock>().Any(label =>
                label.Name == "PaletteResultTarget" && !string.IsNullOrEmpty(label.Text))), budget);
        input.Text = "NoSuchCommandV4";
        await WaitAsync(() => results.ItemCount == 0, budget);
        Send(input, Key.Enter);
        if (!input.IsEffectivelyVisible) throw new InvalidOperationException("Empty palette executed.");
        input.Text = "AL command console";
        await WaitAsync(() => results.ItemCount == 1, budget);
        Send(input, Key.Enter);
        var commands = window.GetVisualDescendants().OfType<CommandsPanel>().Single();
        var prompt = Named<TextBox>(commands, "CommandsInput");
        await WaitAsync(() => prompt.IsFocused && !input.IsEffectivelyVisible, budget);
        Evidence("commands");
        const string font = CapabilityRegistry.FontSize;
        await PreviewCommandAsync(commands, $"{font} = 16", $"Set {font} to 16", true, budget);
        Evidence("commands-preview");
        Send(prompt, Key.Escape);
        await WaitAsync(() => !commands.IsVisible && window.Terminal.IsFocused, budget);

        Press(window, Key.F, chord);
        var query = Named<TextBox>(window, "TerminalSearchQuery");
        var count = Named<TextBlock>(window, "TerminalSearchStatus");
        query.Text = "Żółć";
        await WaitAsync(() => query.IsFocused && count.Text == "1 of 1", budget);
        Evidence("find");
        query.Text = "NoSuchTermV4";
        await WaitAsync(() => count.Text?.StartsWith("No matches", StringComparison.Ordinal) == true, budget);
        Send(query, Key.Escape);
        if (!window.Terminal.IsFocused || grid != window.Terminal.GridSize ||
            window.Controller.Frame!.Runs.Any(r => r.Text.Contains("NoSuchTermV4", StringComparison.Ordinal)))
            throw new InvalidOperationException("Find leaked input, focus or PTY geometry.");
    }

    private static CommandsPanel OpenCommands(TerminalWindow window)
    {
        Press(window, Key.Space, KeyModifiers.Control | KeyModifiers.Shift);
        var commands = window.GetVisualDescendants().OfType<CommandsPanel>().Single();
        if (!commands.IsVisible) throw new InvalidOperationException("Commands panel did not open.");
        return commands;
    }

    private static async Task KeepBusyAsync(SessionController controller, TerminalView terminal, Guid session,
        TimeSpan budget)
    {
        await terminal.DispatchInputAsync("ping -t 127.0.0.1\r");
        await UntilIdleAsync(controller, session, false, budget);
    }

    private static async Task UntilIdleAsync(SessionController controller, Guid session, bool expected, TimeSpan budget)
    {
        var watch = Stopwatch.StartNew();
        bool? idle;
        while ((idle = await controller.ReadIdleAsync(session)) != expected)
        {
            if (watch.Elapsed > budget)
            {
                var prompts = await controller.ReadPromptsAsync();
                throw new TimeoutException($"Prompts {string.Join(',', prompts?.Rows ?? [])} history {prompts?.History} " +
                    $"cursor {controller.Frame?.CursorRow}. Idle is {idle?.ToString() ?? "unknown"}, expected {expected}. Screen: " +
                    string.Join(" | ", controller.Frame?.Runs.Select(run => $"{run.Row}:{run.Text.TrimEnd()}") ?? []) +
                    $" cursor {controller.Frame?.CursorRow}");
            }
            await Task.Delay(50);
        }
    }

    private static async Task CheckDetachedEndAsync(TerminalWindow window, ListBox overview, TimeSpan budget)
    {
        var controller = window.Controller;
        var dialogs = AlDialogHost.For(window);
        using var limit = new CancellationTokenSource(budget);
        await using var other = await Connection.OpenAsync(limit.Token);
        var shell = await other.CreateAsync("cmd", 80, 24, limit.Token);
        using var process = Process.GetProcessById(shell.ProcessId);
        var buttonName = $"OverviewEnd_{shell.Id:N}";
        async Task EndAsync(long epoch)
        {
            await WaitAsync(() => overview.Items.OfType<SessionOverviewRow>().Any(row =>
                row.Id == shell.Id && row.Target.Session.Epoch == epoch) &&
                window.GetVisualDescendants().OfType<Button>().Any(b => b.Name == buttonName), budget);
            Click(Named<Button>(window, buttonName));
            await WaitAsync(() => dialogs.Title == "End terminal?", budget);
            Click(dialogs.Surface!.GetVisualDescendants().OfType<Button>().Single(b => WorkspaceButtonStyle.GetCaption(b.Content) == "End terminal"));
        }
        try
        {
            await EndAsync(shell.Epoch);
            await WaitAsync(() => window.Notices.History.Any(notice => notice.Text.StartsWith("Another window controls", StringComparison.Ordinal)), budget);
            var held = (await other.ListAsync(limit.Token)).Single(s => s.Id == shell.Id);
            if (!held.CanWrite || held.Epoch != shell.Epoch || process.HasExited)
                throw new InvalidOperationException("Ending a detached row took another writer's lease.");
            await other.DetachAsync(shell.Id, limit.Token);
            await EndAsync(held.Epoch + 1);
            await WaitAsync(() => process.HasExited && !overview.Items.OfType<SessionOverviewRow>()
                .Any(row => row.Id == shell.Id) && controller.Current is null, budget);
        }
        finally
        {
            if (!process.HasExited)
            {
                var current = await other.AttachAsync(shell.Id, CancellationToken.None);
                if (!current.CanWrite) current = await other.ClaimAsync(shell.Id, current.Epoch, CancellationToken.None);
                if (current.CanWrite) await other.CloseAsync(shell.Id, current.Epoch, CancellationToken.None);
            }
        }
    }

    private static async Task WaitAsync(Func<bool> ready, TimeSpan budget)
    {
        using var timeout = new CancellationTokenSource(budget);
        while (!ready()) await Task.Delay(20, timeout.Token);
    }

    private static async Task PreviewCommandAsync(CommandsPanel commands, string text, string expected, bool valid, TimeSpan budget)
    {
        Named<TextBox>(commands, "CommandsInput").Text = text;
        var preview = Named<Button>(commands, "PreviewCommand");
        await WaitAsync(() => preview.IsEnabled, budget);
        Click(preview);
        var output = Named<TextBlock>(commands, "CommandsOutput");
        if (output.Text != expected || Named<Button>(commands, "ExecuteCommand").IsEnabled != valid)
            throw new InvalidOperationException($"Unexpected preview for {text}: {output.Text}");
    }

    private static async Task RunCommandAsync(CommandsPanel commands, string text, string preview, string result, TimeSpan budget)
    {
        await PreviewCommandAsync(commands, text, preview, true, budget);
        Click(Named<Button>(commands, "ExecuteCommand"));
        await WaitAsync(() => Named<TextBlock>(commands, "CommandsOutput").Text == result, budget);
    }

    private static Task ReadStyleAsync(CommandsPanel commands, string id, string value, TimeSpan budget) =>
        RunCommandAsync(commands, id, $"Read {id}", $"{id} = {value}", budget);

    private static async Task CheckAlcAsync(TerminalWindow window, TimeSpan budget)
    {
        const string font = CapabilityRegistry.FontSize;
        const string theme = CapabilityRegistry.Theme;
        const string split = CapabilityRegistry.SplitView;
        const KeyModifiers chord = KeyModifiers.Control | KeyModifiers.Shift;
        var terminal = window.Terminal;
        var controller = window.Controller;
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

        Press(window, Key.T, chord);
        await WaitAsync(() => controller.CanWrite && controller.Current?.Id != first.Id, budget);
        var second = controller.Current!;
        try
        {
            commands = OpenCommands(window);
            await ReadStyleAsync(commands, font, CapabilityRegistry.DefaultFontSize.ToString(), budget);
            await ReadStyleAsync(commands, theme, "\"Midnight\"", budget);
            commands.Dismiss();
        }
        finally
        {
            await controller.CloseAsync(second.Id, second.Epoch);
            await controller.AttachAsync(first.Id, keepTabs: true);
        }
        await WaitAsync(() => controller.CanWrite && controller.Current?.Id == first.Id, budget);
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

    private static async Task CheckResourcesAsync(TerminalWindow window, TimeSpan budget)
    {
        const string cap = CapabilityRegistry.CpuLimit;
        var controller = window.Controller;
        var session = controller.Current ?? throw new InvalidOperationException("Resource probe requires a session.");
        using var timeout = new CancellationTokenSource(budget);
        var original = await controller.ReadResourcesAsync(session.Id, null, null, timeout.Token);
        if (original.LocalMemoryBytes.State != ResourceReadingState.Unconfigured ||
            original.LocalProcesses.State != ResourceReadingState.Unconfigured ||
            original.LocalCpuBasisPoints.State != ResourceReadingState.Unconfigured ||
            original.RequestedCpuBasisPoints.State != ResourceReadingState.Unconfigured ||
            original.AncestorCpuBasisPoints.State != ResourceReadingState.Unknown)
            throw new InvalidOperationException("An ordinary shell must start without limits.");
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

    private static async Task CheckThemesAsync(TerminalWindow window, TimeSpan budget)
    {
        var controller = window.Controller;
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

    private static async Task CheckWorkspaceAsync(TerminalWindow window, Guid original, TimeSpan budget)
    {
        var controller = window.Controller;
        const KeyModifiers chord = KeyModifiers.Control | KeyModifiers.Shift;
        void Press(Key key, KeyModifiers modifiers = chord)
        {
            var args = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers };
            window.Terminal.RaiseEvent(args);
            if (!args.Handled) throw new InvalidOperationException($"Unhandled key {key}");
        }
        async Task WaitAsync(Func<bool> ready, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(ready))] string? step = null)
        {
            using var timeout = new CancellationTokenSource(budget);
            try { while (!ready()) await Task.Delay(20, timeout.Token); }
            catch (OperationCanceledException)
            {
                throw new TimeoutException($"Workspace timed out on {step}. {controller.Message} " +
                    $"Current: {controller.Current}. Notices: {string.Join(" | ", window.Notices.History.Take(4).Select(notice => notice.Text))}");
            }
        }

        Press(Key.P);
        var profilePalette = window.GetVisualDescendants().OfType<CommandPalette>().Single();
        var profileSearch = profilePalette.GetVisualDescendants().OfType<TextBox>().Single();
        profileSearch.Text = "choose default shell";
        await Task.Delay(100);
        profileSearch.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        ComboBox? List(string name) => window.GetVisualDescendants().OfType<ComboBox>()
            .SingleOrDefault(c => c.Name == name && c.IsEffectivelyVisible && c.IsEffectivelyEnabled);
        await WaitAsync(() => List("SettingsDefaultShell") is not null);
        var profileChoices = List("SettingsDefaultShell")!;
        var cmdIndex = Array.IndexOf(controller.Shells.ToArray(), "cmd");
        if (cmdIndex < 0) throw new InvalidOperationException("CMD missing from available shells.");
        profileChoices.SelectedIndex = cmdIndex + 1;
        await WaitAsync(() => window.Notices.History.Any(notice => notice.Text.Contains("Command Prompt")));
        if (controller.Current?.Id != original)
            throw new InvalidOperationException("Changing the profile replaced the existing session.");

        Press(Key.P);
        profileSearch.Text = "choose limit group";
        await Task.Delay(100);
        profileSearch.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        const string smallGroup = "Small (up to 16 terminals)";
        await WaitAsync(() => List("SettingsAdmissionDomain")?.Items.OfType<string>().Contains(smallGroup) == true);
        List("SettingsAdmissionDomain")!.SelectedItem = smallGroup;
        await WaitAsync(() => window.Notices.History.Any(notice => notice.Text.Contains(smallGroup)));
        window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "HomeReturnToTerminal")
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await WaitAsync(() => !window.GetVisualDescendants().OfType<WorkspaceToolHost>().Single().IsVisible);

        Press(Key.T);
        await WaitAsync(() => !controller.Busy && controller.CanWrite && controller.Current?.Id != original);
        var second = controller.Current!;
        if (second.Shell != "cmd")
            throw new InvalidOperationException("New tab did not use the explicitly selected profile.");
        SessionInfo? third = null;
        try
        {
            Button Tab(SessionInfo session) => window.GetVisualDescendants().OfType<Button>().Single(button =>
                button.ContextMenu is not null && button.Name == $"WorkspaceTab_{session.Id:N}");
            void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

            Press(Key.T);
            await WaitAsync(() => !controller.Busy && controller.CanWrite && controller.Current is { } current &&
                current.Id != original && current.Id != second.Id);
            third = controller.Current!;
            var first = controller.Sessions.Single(session => session.Id == original);
            using var domainTimeout = new CancellationTokenSource(budget);
            var thirdWriter = controller.ActiveWriter ?? throw new InvalidOperationException("Third writer missing.");
            var domains = await controller.ReadDomainsAsync(domainTimeout.Token);
            if (domains.RootReservedSlots != 3 || domains.Domains.Single(d => d.Id == "background").ReservedSlots != 2 ||
                domains.Domains.Single(d => d.Id == "local").ReservedSlots != 1)
                throw new InvalidOperationException("Shells were not charged to their selected domains.");

            var limited = await controller.SetDomainLimitAsync(thirdWriter, "background", 2, domainTimeout.Token);
            if (limited.Domains.Single(d => d.Id == "background").SlotLimit != 2)
                throw new InvalidOperationException("Domain update did not return the configured limit.");
            try
            {
                await controller.SetDomainLimitAsync(thirdWriter, "background", 1, domainTimeout.Token);
                throw new IOException("Host lowered a domain below its reservations.");
            }
            catch (InvalidOperationException failure) when (failure.Message == SessionErrorCodes.DomainLimitInUse) { }
            try
            {
                await controller.SetDomainLimitAsync(thirdWriter, "local", 4, domainTimeout.Token);
                throw new IOException("Writer changed the limit in another domain.");
            }
            catch (InvalidOperationException failure) when (failure.Message == SessionErrorCodes.DomainMismatch) { }
            var restoredLimit = await controller.SetDomainLimitAsync(thirdWriter, "background", 16, domainTimeout.Token);
            if (restoredLimit.Domains.Single(d => d.Id == "background").SlotLimit != 16)
                throw new InvalidOperationException("Domain limit was not restored.");
            _ = Tab(third);
            Click(Tab(first));
            await WaitAsync(() => !controller.Busy && controller.CanWrite && controller.Current?.Id == original);
            var stale = controller.ActiveWriter ?? throw new InvalidOperationException("First writer missing.");
            Click(Tab(second));
            await WaitAsync(() => !controller.Busy && controller.CanWrite && controller.Current?.Id == second.Id);
            Click(Tab(first));
            await WaitAsync(() => !controller.Busy && controller.CanWrite && controller.Current?.Id == original);
            var restored = controller.ActiveWriter ?? throw new InvalidOperationException("First writer was not restored.");
            if (restored.Id != stale.Id || restored.Epoch != stale.Epoch || restored.Activation == stale.Activation)
                throw new InvalidOperationException("A-B-A did not restore the original lease with a new activation.");

            await controller.ResizeAsync(window.Terminal.GridSize, restored);
            await WaitAsync(() => controller.Frame is { } settled &&
                (settled.Columns, settled.Rows) == window.Terminal.GridSize);
            var frame = controller.Frame ?? throw new InvalidOperationException("Restored writer has no frame.");
            var resize = (frame.Columns == 43 ? 44 : 43, frame.Rows == 13 ? 14 : 13);
            await controller.ResizeAsync(resize, stale);
            await controller.WriteAsync("key OLD ACTIVATION\r", stale);
            await DesktopProbe.DrawAsync(window.Terminal, f => f.Runs.Any(r => r.Text.Contains("KEY ACK CURRENT ACTIVATION")),
                () => controller.WriteAsync("key CURRENT ACTIVATION\r", restored), budget);
            if (controller.Frame is not { } latest || latest.Columns != frame.Columns || latest.Rows != frame.Rows ||
                latest.Runs.Any(run => run.Text.Contains("OLD ACTIVATION", StringComparison.Ordinal)))
                throw new InvalidOperationException("A stale activation wrote or resized the restored session.");

            var detachThird = Tab(third).ContextMenu!.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "Move to background"));
            detachThird.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await WaitAsync(() => !controller.Busy && !window.GetVisualDescendants().OfType<Button>().Any(button =>
                button.ContextMenu is not null && button.Name == $"WorkspaceTab_{third.Id:N}"));
            if (controller.ActiveWriter != restored || !controller.Sessions.Any(s => s.Id == third.Id &&
                s.ProcessId == third.ProcessId && !s.Exited))
                throw new InvalidOperationException("Moving an inactive screen to background changed the writer or ended its shell.");

            await CheckTakeoverAsync(window, first, restored, budget);
            Press(Key.O);
            await Task.Delay(250);
            Press(Key.P);
            var palette = window.GetVisualDescendants().OfType<CommandPalette>().Single();
            if (!palette.IsVisible) throw new InvalidOperationException("Palette did not open.");
            var search = palette.GetVisualDescendants().OfType<TextBox>().Single();
            search.Text = "overview";
            await Task.Delay(100);
            search.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
            if (palette.IsVisible) throw new InvalidOperationException("Palette did not execute.");
            Press(Key.Tab);
            await WaitAsync(() => !controller.Busy && controller.CanWrite && controller.Current?.Id == second.Id);
            await KeepBusyAsync(controller, window.Terminal, second.Id, budget);
            Press(Key.W);
            await WaitAsync(() => AlDialogHost.For(window).Title == "Close pane?");
            Click(AlDialogHost.For(window).Surface!.GetVisualDescendants().OfType<Button>().Single(b =>
                WorkspaceButtonStyle.GetCaption(b.Content) == "Move to background"));
            await WaitAsync(() => !controller.Busy && controller.CanWrite && controller.Current?.Id == original);
            if (!controller.Sessions.Any(s => s.Id == second.Id)) throw new InvalidOperationException("Tab killed session.");

            await controller.AttachAsync(third.Id, keepTabs: true);
            if (controller.Current?.Id == third.Id && !controller.CanWrite)
                await controller.TakeAsync();
            await WaitAsync(() => !controller.Busy && controller.CanWrite && controller.Current?.Id == third.Id);
            var menu = window.Terminal.ContextMenu!;
            window.Terminal.RaiseEvent(new ContextRequestedEventArgs { RoutedEvent = Control.ContextRequestedEvent });
            var endThird = menu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "End terminal…"));
            endThird.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            menu.Close();
            await WaitAsync(() => AlDialogHost.For(window).Title == "End terminal?");
            var dialog = AlDialogHost.For(window).Surface!;
            Click(dialog.GetVisualDescendants().OfType<Button>().Single(b => WorkspaceButtonStyle.GetCaption(b.Content) == "End terminal"));
            await WaitAsync(() => !controller.Busy && controller.CanWrite && controller.Current?.Id == original);
            if (controller.Sessions.Any(s => s.Id == third.Id))
                throw new InvalidOperationException("Confirmed end did not close the selected session.");

        }
        finally
        {
            foreach (var extra in new[] { second, third }.OfType<SessionInfo>())
            {
                if (!controller.Sessions.Any(s => s.Id == extra.Id)) continue;
                await controller.AttachAsync(extra.Id, keepTabs: true);
                await controller.TakeAsync();
                if (controller.Current is { CanWrite: true } active && active.Id == extra.Id)
                    await controller.CloseAsync(active.Id, active.Epoch);
            }
            await controller.AttachAsync(original, keepTabs: true);
        }
        await WaitAsync(() => controller.CanWrite && controller.Frame is { Alternate: true });
        await Task.Delay(300);
    }

    private static async Task CheckTakeoverAsync(TerminalWindow first, SessionInfo session, SessionTarget oldWriter, TimeSpan budget)
    {
        var controller = first.Controller;
        var second = new TerminalWindow(diagnostic: true) { ShowActivated = false, ShowInTaskbar = false };
        var other = second.Controller;
        async Task WaitAsync(Func<bool> ready, [System.Runtime.CompilerServices.CallerArgumentExpression(nameof(ready))] string? step = null)
        {
            using var timeout = new CancellationTokenSource(budget);
            try { while (!ready()) await Task.Delay(20, timeout.Token); }
            catch (OperationCanceledException)
            {
                throw new TimeoutException($"Takeover timed out on {step}. First: {controller.Message}, second: {other.Message}.");
            }
        }

        second.Show();
        try
        {
            await other.StartAsync();
            await other.AttachAsync(session.Id);
            await WaitAsync(() => other.Frame is not null);
            if (other.Generation != controller.Generation || other.Current is not { CanWrite: false } observer ||
                observer.Id != session.Id || observer.ProcessId != session.ProcessId || observer.Epoch != oldWriter.Epoch)
                throw new InvalidOperationException("Second window did not join the original session as observer.");

            await other.TakeAsync();
            await WaitAsync(() => other.CanWrite && !controller.CanWrite && controller.Current?.Epoch == oldWriter.Epoch + 1);
            if (other.Current is not { } writer || writer.Id != session.Id || writer.ProcessId != session.ProcessId ||
                writer.Epoch != oldWriter.Epoch + 1 || controller.Current?.Id != session.Id)
                throw new InvalidOperationException("Takeover changed the session or advanced the epoch more than once.");
            await controller.WriteAsync("key FORMER WRITER\r", oldWriter);
            await DesktopProbe.DrawAsync(second.Terminal, f => f.Runs.Any(r => r.Text.Contains("KEY ACK SECOND WINDOW")),
                () => second.Terminal.DispatchInputAsync("key SECOND WINDOW\r"), budget);
            await WaitAsync(() => controller.Frame?.Runs.Any(run => run.Text.Contains("KEY ACK SECOND WINDOW")) == true);
            if (controller.Frame!.Runs.Any(run => run.Text.Contains("FORMER WRITER", StringComparison.Ordinal)))
                throw new InvalidOperationException("The former writer affected the shared session.");
        }
        finally
        {
            second.Close();
        }
        // Closing the writer advances the lease before a new takeover can be accepted.
        await WaitAsync(() => controller.Current is { CanWrite: false } released &&
            released.Id == session.Id && released.Epoch == oldWriter.Epoch + 2);
        await controller.TakeAsync();
        await WaitAsync(() => controller.CanWrite && controller.Current?.Epoch == oldWriter.Epoch + 3);
        if (controller.Current?.ProcessId != session.ProcessId)
            throw new InvalidOperationException("Reacquiring input after window close replaced the shell.");
    }
}
