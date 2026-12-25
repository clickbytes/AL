using AL.Session.Client;
using AL.Session.Contracts;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace AL.Desktop;

internal static partial class PaneWorkspaceProbe
{
    internal static Window Window(IClassicDesktopStyleApplicationLifetime lifetime, string path)
    {
        lifetime.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var owner = new Window { Width = 260, Height = 120, ShowInTaskbar = false, ShowActivated = false };
        var exitCode = 1;
        owner.Closed += (_, _) => lifetime.Shutdown(exitCode);
        owner.Opened += async (_, _) =>
        {
            try
            {
                var report = await RunAsync(path);
                await WriteAsync(path, report);
                exitCode = 0;
            }
            catch (Exception failure)
            {
                await WriteAsync(path, $"FAIL {failure}");
            }
            finally { owner.Close(); }
        };
        return owner;
    }

    private static async Task<string> RunAsync(string path)
    {
        Require(Guid.TryParse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE"), out var instance) &&
            instance != Guid.Empty && File.Exists(Path.Combine(AppContext.BaseDirectory, "AL.SessionProbe.exe")) &&
            File.Exists(Path.Combine(AppContext.BaseDirectory, "TerminalFixture.exe")), "isolated lab bundle");
        // Ends a probe that hangs. On a busy computer a good run takes several times as long as on a free one.
        using var budget = new CancellationTokenSource(TimeSpan.FromSeconds(150));
        var token = budget.Token;
        await using var client = await SessionClient.OpenAsync(token);
        Require((await client.ListAsync(token)).Length == 0, "empty owner");
        var mainWindowResult = await CheckMainWindowAsync(client, path, token);
        var agentResult = await CheckAgentPaneAsync(client, token) + " " + await CheckAgentSplitAsync(client, token);
        var created = new List<SessionInfo>();
        PaneWorkspaceWindow? workspace = null;
        TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        try
        {
            foreach (var tag in new[] { "A", "B" })
            {
                var session = await client.CreateAsync("cmd", 96, 25, token);
                created.Add(session);
                await client.WriteAsync(session.Id, session.Epoch, $".\\TerminalFixture.exe {tag}\r", token);
                while (!Contains((await client.ReadAsync(session.Id, -1, token)).Frame, $"FIXTURE READY token={tag}"))
                    await Task.Delay(25, token);
            }

            var first = created[0];
            var second = created[1];
            workspace = new PaneWorkspaceWindow(first.Id, TerminalTheme.Carbon);
            workspace.Closed += (_, _) => closed.TrySetResult();
            workspace.Show();
            await WaitAsync(() => Panes(workspace).Count(p => Attached(p, first)) == 1 &&
                Control<Button>(workspace, "Split right").IsEffectivelyEnabled, "initial pane connected", token);
            var topLeft = Panes(workspace).Single();

            await SplitAsync(workspace, "Split right", second, 2, token);
            var topRight = Panes(workspace).Single(p => p.Controller.Current?.Id == second.Id);
            var bottomRight = await SplitAsync(workspace, "Split down", second, 3, token);
            Require(Press(bottomRight.Terminal, Key.Left, KeyModifiers.Alt), "directional focus");
            var bottomLeft = await SplitAsync(workspace, "Split down", first, 4, token);

            await WaitAsync(() => GridIsReady(workspace, topLeft, topRight, bottomLeft, bottomRight), "render 2x2 geometry", token);
            Require(Panes(workspace).All(pane => !pane.Controller.CanWrite), "duplicates start as observers");
            await TakeAsync(bottomLeft, token);
            var firstEpoch = bottomLeft.Controller.Current!.Epoch;
            await TakeAsync(topLeft, token);
            await WaitAsync(() => bottomLeft.Controller.Current is { CanWrite: false } before &&
                before.Epoch == firstEpoch + 1 && topLeft.Terminal.CanWrite, "writer downgrade reaches duplicate", token);

            await SendMarkerAsync(topLeft, "WORKSPACE-LEFT", token);
            await WaitAsync(() => Contains(bottomLeft.Controller.Frame, "KEY ACK WORKSPACE-LEFT"), "first observer receives output", token);
            Require(!Contains(topRight.Controller.Frame, "KEY ACK WORKSPACE-LEFT"), "independent session");
            await TakeAsync(topRight, token);
            await SendMarkerAsync(topRight, "WORKSPACE-RIGHT", token);
            await WaitAsync(() => Contains(bottomRight.Controller.Frame, "KEY ACK WORKSPACE-RIGHT"), "second observer receives output", token);
            Require(!Contains(topLeft.Controller.Frame, "KEY ACK WORKSPACE-RIGHT"), "input stays in selected session");

            var swapDestination = Position(workspace, bottomRight);
            Click(Control<Button>(workspace, "Swap next"));
            await WaitAsync(() => Position(workspace, topRight) == swapDestination, "swap changes position", token);
            topRight.FocusTerminal();
            Require(topRight.Terminal.IsFocused && topRight.Terminal.CanWrite,
                $"moved pane selected before reposition {Describe(workspace)}");
            var oldPosition = Position(workspace, topRight);
            Click(Control<Button>(workspace, "Move left"));
            await WaitAsync(() => Position(workspace, topRight).X < oldPosition.X && topRight.Bounds.Width > 0,
                $"move changes position from {oldPosition}", token, () => Describe(workspace));
            Require(Panes(workspace).Count == 4 && Attached(topRight, second), "reorder retains the attached pane");
            Click(Control<Button>(workspace, "Move to background"));
            await WaitAsync(() => Panes(workspace).Count == 3 && !Panes(workspace).Contains(topRight) &&
                Control<Button>(workspace, "Split right").IsEffectivelyEnabled, "detach disposes writer pane", token);

            var remaining = await client.ListAsync(token);
            Require(remaining.Any(session => session.Id == second.Id && session.ProcessId == second.ProcessId) &&
                Attached(bottomRight, second), "detach retains original shell and observer");
            return $"PASS grid=2x2 panes=4 sessions=2 duplicate_observers=2 " +
                $"first_pid={first.ProcessId} second_pid={second.ProcessId} " +
                $"writer_epoch={firstEpoch + 1} input=isolated swap=true move=true detached=true {mainWindowResult} {agentResult}";
        }
        finally
        {
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            if (workspace is not null)
            {
                workspace.Close();
                await closed.Task.WaitAsync(cleanup.Token);
            }
            foreach (var session in created)
            {
                var current = (await client.ListAsync(cleanup.Token)).SingleOrDefault(item => item.Id == session.Id);
                if (current is null) continue;
                var writer = current.CanWrite ? current : await client.TakeAsync(current.Id, current.Epoch, cleanup.Token);
                await client.CloseAsync(writer.Id, writer.Epoch, cleanup.Token);
            }
            Require((await client.ListAsync(cleanup.Token)).Length == 0, "all test shells closed");
        }
    }

    // Home comes when the window knows that it has no screen.
    private static async Task<Button> HomeStartAsync(TerminalWindow window, CancellationToken token)
    {
        Button? start = null;
        await WaitAsync(() => (start = window.GetVisualDescendants().OfType<Button>().SingleOrDefault(button =>
                button.Name == "HomeNewTerminal")) is { IsEffectivelyEnabled: true, IsEffectivelyVisible: true },
            "Home offers a new terminal", token);
        return start!;
    }

    private static async Task<string> CheckMainWindowAsync(SessionClient client, string path, CancellationToken token)
    {
        var window = new TerminalWindow(diagnostic: true) { ShowInTaskbar = false, ShowsHomeWithoutScreen = true };
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        window.Closed += (_, _) => closed.TrySetResult();
        window.Show();
        try
        {
            await window.Controller.StartAsync();
            Click(await HomeStartAsync(window, token));
            // The palette offers no split while the start is not over.
            await WaitAsync(() => window.Controller is { Busy: false, Current: { Exited: false, CanWrite: true }, Frame: not null },
                "main window initial shell", token);
            var first = window.Controller.Current!;
            var palette = window.GetVisualDescendants().OfType<CommandPalette>().Single();
            Click(window.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "OpenCommandPalette"));
            Require(palette.IsVisible, "main window command palette opens");
            var search = palette.GetVisualDescendants().OfType<TextBox>().Single();
            search.Text = "Split right";
            await WaitAsync(() => palette.GetVisualDescendants().OfType<ListBox>().Single().Items.Count == 1,
                "main window exposes split command", token);
            Require(!palette.GetVisualDescendants().Any(control => control.Name == "PaletteResultUnavailable"),
                "main window can split");
            search.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });

            var firstTerminal = window.Terminal;
            await WaitAsync(() => Panes(window).SingleOrDefault() is { } pane && pane.Controller.CanWrite &&
                pane.Controller.Frame is not null && pane.Terminal.IsFocused &&
                pane.TranslatePoint(default, window) is { } right && firstTerminal.TranslatePoint(default, window) is { } left &&
                right.X > left.X, "main window split geometry, writer, and focus", token,
                () => $"primary focus={firstTerminal.IsFocused} position={firstTerminal.TranslatePoint(default, window)} " +
                    $"status={window.Controller.Message} panes={Describe(window)}");
            var rightPane = Panes(window).Single();
            var second = rightPane.Controller.Current!;
            Require(second.Id != first.Id && second.ProcessId > 0 && first.ProcessId > 0 &&
                second.ProcessId != first.ProcessId, "main window has two independent processes");

            var rightMarker = second.Shell is "pwsh" or "powershell" ? "G2-RIGHT-ŻÓŁĆ" : "G2-RIGHT";
            await SendShellMarkerAsync(rightPane.Terminal, rightPane.Controller, rightMarker, token);
            Require(Press(rightPane.Terminal, Key.Left, KeyModifiers.Alt), "main window focus left handled");
            await WaitAsync(() => firstTerminal.IsFocused && !rightPane.Terminal.IsFocused, "main window focuses left terminal", token);
            var leftMarker = first.Shell is "pwsh" or "powershell" ? "G2-LEFT-ŹRÓDŁO" : "G2-LEFT";
            await SendShellMarkerAsync(firstTerminal, window.Controller, leftMarker, token);

            Require(!ContainsLine(window.Controller.Frame, rightMarker) && !ContainsLine(rightPane.Controller.Frame, leftMarker),
                "main window dispatches input to the focused terminal only");
            var sessions = await client.ListAsync(token);
            Require(sessions.Length == 2 && sessions.Any(item => SameProcess(item, first)) &&
                sessions.Any(item => SameProcess(item, second)), "main window retains both live shell identities");
            PreviewProbe.Capture(window, Path.ChangeExtension(path, "split.png"));
            await CheckEditorsAsync(window, path, rightPane, rightMarker, token);
            await CheckFullSessionAsync(window, client, path, first, second, token);
            return $"full_session=1/2/5/4 move_return=true menu_maximize=true catalog_roundtrip=true dynamic_screen_row=true maximize=true cross_screen_input=isolated main_split=true main_focus=true main_input=isolated main_first_pid={first.ProcessId} main_second_pid={second.ProcessId}";
        }
        finally
        {
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(60));
            if (window.IsVisible) window.Close();
            await closed.Task.WaitAsync(cleanup.Token);
            foreach (var session in await client.ListAsync(cleanup.Token))
            {
                var attached = await client.AttachAsync(session.Id, cleanup.Token);
                var writer = attached.CanWrite ? attached : await client.TakeAsync(attached.Id, attached.Epoch, cleanup.Token);
                await client.CloseAsync(writer.Id, writer.Epoch, cleanup.Token);
            }
            Require((await client.ListAsync(cleanup.Token)).Length == 0, "main window probe closes both shells");
        }
    }

    private static async Task CheckEditorsAsync(TerminalWindow window, string path, WorkspacePaneView right,
        string marker, CancellationToken token)
    {
        const KeyModifiers chord = KeyModifiers.Control | KeyModifiers.Shift;
        var left = window.Terminal;
        var grid = right.Terminal.GridSize;
        Require(Press(left, Key.Right, KeyModifiers.Alt), "focus right before Find");
        Require(Press(right.Terminal, Key.F, chord), "open Find in right pane");
        var search = window.GetVisualDescendants().OfType<TerminalSearchPanel>().Single();
        var input = search.GetVisualDescendants().OfType<TextBox>().Single();
        await right.Terminal.DispatchInputAsync("echo V4-FIND-LEAK\r");
        await left.DispatchInputAsync("echo V4-FIND-LEAK\r");
        input.Text = marker;
        var count = search.GetVisualDescendants().OfType<TextBlock>().Single(x => x.Name == "TerminalSearchStatus");
        await WaitAsync(() => count.Text?.Contains(" of ") == true && input.IsFocused, "right pane search", token);
        window.UpdateLayout();
        Require(search.TranslatePoint(default, right.Terminal) is { } origin && Math.Abs(origin.Y) <= 1 &&
            Math.Abs(origin.X + search.Bounds.Width - right.Terminal.Bounds.Width) <= 1 &&
            right.Terminal.GridSize == grid, "Find anchored to right terminal");
        PreviewProbe.Capture(window, Path.ChangeExtension(path, "find-right.png"));
        search.Dismiss();
        Require(Press(right.Terminal, Key.Space, chord), "open Commands in right pane");
        var panel = window.GetVisualDescendants().OfType<CommandsPanel>().Single();
        var prompt = panel.GetVisualDescendants().OfType<TextBox>().Single(x => x.Name == "CommandsInput");
        await right.Terminal.DispatchInputAsync("echo V4-ALC-LEAK\r");
        prompt.Text = AL.Commands.CapabilityRegistry.FontSize + " = 19";
        var preview = panel.GetVisualDescendants().OfType<Button>().Single(x => x.Name == "PreviewCommand");
        var execute = panel.GetVisualDescendants().OfType<Button>().Single(x => x.Name == "ExecuteCommand");
        await WaitAsync(() => preview.IsEnabled, "preview ready", token);
        Click(preview);
        Require(execute.IsEnabled, "preview before target change");
        var sizes = (left.TerminalFontSize, right.Terminal.TerminalFontSize);
        left.Focus();
        await WaitAsync(() => !execute.IsEnabled, "stale preview rejected", token);
        Click(execute);
        Require(sizes == (left.TerminalFontSize, right.Terminal.TerminalFontSize), "stale command never changes font");
        window.UpdateLayout();
        PreviewProbe.Capture(window, Path.ChangeExtension(path, "commands-denied.png"));
        panel.Dismiss();
        Require(left.IsFocused, "dismissal preserves new focus");
        var footer = window.GetVisualDescendants().OfType<TextBlock>().Single(x => x.Name == "WorkspaceInputTarget");
        Require(!footer.IsVisible && window.Controller.CanWrite, "restored terminal destination");
        await SendShellMarkerAsync(left, window.Controller, "V4-LEFT-OK", token);
        Require(Press(left, Key.Right, KeyModifiers.Alt), "focus right after Commands");
        await SendShellMarkerAsync(right.Terminal, right.Controller, "V4-RIGHT-OK", token);
        foreach (var frame in new[] { window.Controller.Frame, right.Controller.Frame })
            Require(!ContainsLine(frame, "V4-FIND-LEAK") && !ContainsLine(frame, "V4-ALC-LEAK"),
                "overlays isolate both terminals");
    }

    private static async Task SendShellMarkerAsync(TerminalView terminal, SessionController controller, string marker,
        CancellationToken token)
    {
        await terminal.DispatchInputAsync($"echo {marker}\r");
        await WaitAsync(() => ContainsLine(controller.Frame, marker), $"shell printed {marker}", token);
    }

    private static bool ContainsLine(TerminalFrame? frame, string expected) =>
        frame?.Runs.GroupBy(run => run.Row).Any(row => string.Concat(row.OrderBy(run => run.Column)
            .Select(run => run.Text)).Trim() == expected) == true;

    private static bool SameProcess(SessionInfo current, SessionInfo opened) =>
        !current.Exited && current.Id == opened.Id && current.ProcessId == opened.ProcessId;

    private static async Task<WorkspacePaneView> SplitAsync(PaneWorkspaceWindow window, string name,
        SessionInfo session, int expected, CancellationToken token)
    {
        var selector = window.GetVisualDescendants().OfType<ComboBox>().Single();
        selector.SelectedItem = selector.Items.Cast<object>().Single(item =>
            item.ToString()?.EndsWith($" · {session.ProcessId}", StringComparison.Ordinal) == true);
        var previous = Panes(window);
        Click(Control<Button>(window, name));
        await WaitAsync(() => Panes(window).Count == expected && Control<Button>(window, name).IsEffectivelyEnabled &&
            Panes(window).Except(previous).SingleOrDefault() is { } added && Attached(added, session),
            $"{name}, pane {expected}, shell {session.ProcessId}", token);
        return Panes(window).Except(previous).Single();
    }

    private static async Task TakeAsync(WorkspacePaneView pane, CancellationToken token)
    {
        Click(Control<Button>(pane, "Take control"));
        await WaitAsync(() => pane.Terminal.CanWrite, "acquire pane writer", token);
    }

    private static async Task SendMarkerAsync(WorkspacePaneView pane, string marker, CancellationToken token)
    {
        pane.Terminal.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = $"key {marker}" });
        Press(pane.Terminal, Key.Enter);
        await WaitAsync(() => Contains(pane.Controller.Frame, $"KEY ACK {marker}"), $"routed marker {marker}", token);
    }

    private static bool GridIsReady(Window window, WorkspacePaneView topLeft, WorkspacePaneView topRight,
        WorkspacePaneView bottomLeft, WorkspacePaneView bottomRight)
    {
        var (tl, tr, bl, br) = (Position(window, topLeft), Position(window, topRight),
            Position(window, bottomLeft), Position(window, bottomRight));
        return tl.X < tr.X && bl.X < br.X && tl.Y < bl.Y && tr.Y < br.Y &&
            Math.Abs(tl.X - bl.X) < 2 && Math.Abs(tr.X - br.X) < 2 &&
            Math.Abs(tl.Y - tr.Y) < 2 && Math.Abs(bl.Y - br.Y) < 2;
    }

    private static Point Position(Window window, WorkspacePaneView pane) =>
        pane.TranslatePoint(default, window) ?? default;

    private static string Describe(Window window) => string.Join("; ", Panes(window).Select(pane =>
        $"session={pane.Controller.Current?.Id:N} position={Position(window, pane)} " +
        $"focused={pane.Terminal.IsFocused} writer={pane.Terminal.CanWrite} border={pane.BorderBrush}"));

    private static bool Attached(WorkspacePaneView pane, SessionInfo expected) =>
        pane.Controller.Current is { } current && current.Id == expected.Id &&
        current.ProcessId == expected.ProcessId && pane.Controller.Frame is not null;

    private static List<WorkspacePaneView> Panes(Control window) =>
        window.GetVisualDescendants().OfType<WorkspacePaneView>().ToList();

    private static T Control<T>(Control parent, string label) where T : ContentControl =>
        parent.GetVisualDescendants().OfType<T>().Single(control => WorkspaceButtonStyle.GetCaption(control.Content) == label);

    private static bool Contains(TerminalFrame? frame, string expected) =>
        frame?.Runs.GroupBy(run => run.Row).Any(row => string.Concat(row.OrderBy(run => run.Column)
            .Select(run => run.Text)).Contains(expected, StringComparison.Ordinal)) == true;

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static bool Press(TerminalView terminal, Key key, KeyModifiers modifiers = KeyModifiers.None)
    {
        var args = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers };
        terminal.RaiseEvent(args);
        return args.Handled;
    }

    private static async Task WaitAsync(Func<bool> ready, string stage, CancellationToken token, Func<string>? details = null)
    {
        try
        {
            while (!ready()) await Task.Delay(25, token);
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw new TimeoutException(details is null ? stage : $"{stage}: {details()}");
        }
    }

    private static void Require(bool condition, string stage)
    {
        if (!condition) throw new InvalidOperationException(stage);
    }

    private static async Task WriteAsync(string path, string content)
    {
        using var report = new StreamWriter(new FileStream(path, FileMode.CreateNew));
        await report.WriteLineAsync(content);
    }
}
