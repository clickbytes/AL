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

internal static class PreviewWindowLifecycle
{
    internal static async Task CheckWindowLifecycleAsync(string previewPath, TimeSpan budget)
    {
        var window = new TerminalWindow { ShowInTaskbar = false };
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        window.Closed += (_, _) => closed.TrySetResult();
        window.Show();
        var link = window.Controller;
        SessionController Shown() => window.ActiveController;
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
                "Terminal" => Shown().Current is not null && !label.IsVisible,
                _ => label.Text == expected
            };
        }
        static bool Output(TerminalFrame frame, string expected) => frame.Runs.GroupBy(run => run.Row).Any(row =>
            string.Concat(row.OrderBy(run => run.Column).Select(run => run.Text)).Trim() == expected);

        try
        {
            await Ready(() => link.Connected && Named<Button>(window, "NewTerminalTab").IsEffectivelyEnabled &&
                HomeShown(),
                "native window and host ready");
            if (window.WindowState != WindowState.Maximized || link.Sessions.Count != 0 ||
                window.Terminal.CanWrite || !Target("No session"))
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

            var preferred = WorkspaceTabs.Preferred(link.Shells);
            if (preferred is not ("pwsh" or "powershell"))
                throw new InvalidOperationException("G1 needs an installed default PowerShell profile.");
            Click(Named<Button>(window, "NewTerminalTab"));
            await Ready(() => Shown().Frame?.Runs.Any(run => run.Text.Contains('>')) == true, "PowerShell prompt");
            var terminal = window.Terminal;
            shell = Shown().Current;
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
            await ProbeLimits.GiveAsync(Shown(), budget);
            await CheckEditorsAsync(window, outputDirectory, budget);
            await CheckResourceToolsAsync(window, outputDirectory, budget);
            await ToolNavigationProbe.CheckAsync(window, outputDirectory, budget);

            var before = Shown().Frame ?? throw new InvalidOperationException("G1 PowerShell frame missing.");
            window.WindowState = WindowState.Normal;
            window.Width = 760;
            window.Height = 470;
            await Ready(() => Shown().Frame is { } frame && (frame.Columns, frame.Rows) == terminal.GridSize &&
                (frame.Columns != before.Columns || frame.Rows != before.Rows), "native resize reaches the PTY");

            await CheckDockWidthsAsync(window, budget);
            // A running program makes the close ask. An idle shell would end without a question.
            await KeepBusyAsync(Shown(), terminal, created.Id, budget);
            Press(window, Key.W, KeyModifiers.Control | KeyModifiers.Shift);
            await Ready(() => AlDialogHost.For(window).Title == "Close pane?",
                "closing a busy terminal asks first");
            var closePrompt = AlDialogHost.For(window).Surface!;
            Click(closePrompt.GetVisualDescendants().OfType<Button>().Single(b =>
                WorkspaceButtonStyle.GetCaption(b.Content) == "Move to background"));
            await Ready(() => !Shown().Busy && Shown().Current is null && Target("No session"),
                "pane moves to background");
            if (process.HasExited || !link.Sessions.Any(info => info.Id == created.Id &&
                info.ProcessId == created.ProcessId && !info.Exited))
                throw new InvalidOperationException("G1 move to background ended the shell.");

            Click(Named<Button>(window, "ToggleSessionOverview"));
            var overview = Named<ListBox>(window, "SessionOverviewList");
            await Ready(() => overview.IsEffectivelyVisible && overview.Items.OfType<SessionOverviewRow>()
                .Any(row => row.Id == created.Id && row.Pid == created.ProcessId), "open session overview");
            overview.SelectedItem = overview.Items.OfType<SessionOverviewRow>().Single(row => row.Id == created.Id);
            await Ready(() => overview.SelectedItem is SessionOverviewRow { Model.Place: "In background" } &&
                Shown().Current is null, "selecting the terminal does not attach it");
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
                    process.HasExited || Shown().Current is not null)
                    throw new InvalidOperationException("Cancellation changed the lease.");
            }
            Click(Named<Button>(window, $"OverviewShow_{created.Id:N}"));
            await Ready(() => !Shown().Busy && Shown().CanWrite && Shown().Current?.Id == created.Id &&
                Shown().Current!.ProcessId == created.ProcessId && Target("Terminal"), "overview claims the vacant shell");
            terminal = window.Terminal;
            await using var rival = await Connection.OpenAsync(CancellationToken.None);
            var watched = await rival.AttachAsync(created.Id, CancellationToken.None);
            await rival.TakeAsync(created.Id, watched.Epoch, CancellationToken.None);
            await Ready(() => !Shown().Busy && Shown().Current is { CanWrite: false } observer &&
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
            await Ready(() => !Shown().Busy && Shown().CanWrite && Target("Terminal"), "reattached writer");
            // Ctrl+C ends the program that kept the terminal busy.
            await terminal.DispatchInputAsync("\u0003");
            await UntilIdleAsync(Shown(), created.Id, true, budget);
            await DesktopProbe.DrawAsync(terminal, frame => Output(frame, "G1-AFTER-REATTACH"),
                () => terminal.DispatchInputAsync("Write-Output ('G1-' + 'AFTER-REATTACH')\r"), budget);

            var activeSession = Named<Button>(window, $"FullSessionTab_{window.Workspace.Id:N}");
            if (!activeSession.IsEffectivelyVisible || !Named<Border>(window, "ScreenRow").IsEffectivelyVisible)
                throw new InvalidOperationException("A single screen must keep the session tab and the screen row.");
            var menu = OpenPaneMenu(terminal);
            var end = menu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, "End terminal…"));
            if (!end.IsEnabled) throw new InvalidOperationException("End terminal disabled for current writer.");
            end.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            menu.Close();
            await Ready(() => AlDialogHost.For(window).Title == "End terminal?",
                "explicit end confirmation");
            var confirmation = AlDialogHost.For(window).Surface!;
            Click(confirmation.GetVisualDescendants().OfType<Button>().Single(button => WorkspaceButtonStyle.GetCaption(button.Content) == "End terminal"));
            await Ready(() => !Shown().Busy && Shown().Current is null && link.Sessions.Count == 0 &&
                process.HasExited && Target("No session"), "confirmed end exits the PowerShell process");
            await CheckDetachedEndAsync(window, overview, budget);

        }
        finally
        {
            shell ??= link.Sessions.SingleOrDefault();
            window.Close();
            await closed.Task.WaitAsync(budget);
            if (shell is not null) await EndLeftoverAsync(shell.Id);
        }
    }

    /// <summary>Ends a shell that a failed check left behind. Its window is closed, so its input is free.</summary>
    private static async Task EndLeftoverAsync(Guid id)
    {
        await using var connection = await Connection.OpenAsync(CancellationToken.None);
        if ((await connection.ListAsync(CancellationToken.None)).All(info => info.Id != id || info.Exited)) return;
        var session = await connection.AttachAsync(id, CancellationToken.None);
        if (!session.CanWrite) session = await connection.ClaimAsync(id, session.Epoch, CancellationToken.None);
        await connection.CloseAsync(id, session.Epoch, CancellationToken.None);
    }

    private static async Task CheckResourceToolsAsync(TerminalWindow window, string outputDirectory, TimeSpan budget)
    {
        var controller = window.ActiveController;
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
            if (grid != window.Terminal.GridSize || window.ActiveController.Frame is not { } frame ||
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
            window.ActiveController.Frame!.Runs.Any(r => r.Text.Contains("NoSuchTermV4", StringComparison.Ordinal)))
            throw new InvalidOperationException("Find leaked input, focus or PTY geometry.");
    }

    private static async Task CheckDetachedEndAsync(TerminalWindow window, ListBox overview, TimeSpan budget)
    {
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
                .Any(row => row.Id == shell.Id) && window.ActiveController.Current is null, budget);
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
}
