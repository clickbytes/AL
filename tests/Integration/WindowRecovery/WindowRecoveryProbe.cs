using System.Diagnostics;
using AL.Session.Client;
using AL.Session.Contracts;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace AL.Desktop;

internal static partial class WindowRecoveryProbe
{
    private static readonly TimeSpan Budget = TimeSpan.FromSeconds(15);
    internal static Window Window(IClassicDesktopStyleApplicationLifetime lifetime, string reportPath,
        Func<TerminalWindow, TextWriter, Task>? measure = null)
    {
        lifetime.ShutdownMode = Avalonia.Controls.ShutdownMode.OnExplicitShutdown;
        var window = new TerminalWindow(diagnostic: true)
        {
            ShowActivated = false, ShowInTaskbar = false, ShowsHomeWithoutScreen = true
        };
        var code = 2;
        window.Closed += (_, _) => lifetime.Shutdown(code);
        window.Opened += async (_, _) =>
        {
            using var report = new StreamWriter(new FileStream(reportPath, FileMode.CreateNew)) { AutoFlush = true };
            try
            {
                await (measure ?? ExerciseAsync)(window, report);
                code = 0;
            }
            catch (Exception failure)
            {
                report.WriteLine("FAIL " + failure.GetType().Name + " " + failure.Message);
                code = 1;
            }
            finally { window.Close(); }
        };
        return window;
    }

    private static async Task<SessionController> OpenProbePaneAsync(TerminalWindow window, string shell)
    {
        Require(Guid.TryParse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE"), out var instance) &&
            instance != Guid.Empty, "isolated_instance");
        var inventory = window.Controller;
        await inventory.StartAsync();
        Require(inventory.Connected && inventory.Sessions.Count == 0, "fresh_owner");
        var opened = await window.NewScreenAsync(shell, Environment.CurrentDirectory)
            ?? throw new InvalidOperationException("missing_session");
        var pane = window.ActiveController;
        Require(pane != inventory && inventory.Current is null && pane.Generation == inventory.Generation &&
            pane.OwnerProcessId == inventory.OwnerProcessId && pane.Current?.Id == opened.Id, "pane_owner");
        await UntilAsync(() => pane.CanWrite && pane.ActiveWriter.HasValue && window.Terminal.CanWrite, "input");
        return pane;
    }

    private static async Task ExerciseAsync(TerminalWindow window, TextWriter report)
    {
        var controller = await OpenProbePaneAsync(window, "powershell");
        var inventory = window.Controller;
        var terminal = window.Terminal;
        var host = inventory.Generation;
        report.WriteLine("PASS empty_isolated_owner");
        try
        {
            await Draw(terminal, Prompt, () => { terminal.InvalidateVisual(); return Task.CompletedTask; });
            var session = controller.Current ?? throw new InvalidOperationException("missing_session");
            Require(controller.CanWrite && terminal.CanWrite, "write_control");
            await Draw(terminal, frame => Contains(frame, "FIXTURE READY token=A "),
                () => Send(terminal, @".\TerminalFixture.exe A"));
            const string sample = "Za\u017c\u00f3\u0142\u0107 \u4e2d\u6587 e\u0301";
            await Draw(terminal, frame => Contains(frame, ("KEY ACK " + sample).Normalize()),
                () => Send(terminal, "key " + sample));
            report.WriteLine("PASS routed_unicode fixture_ack");

            var initial = terminal.GridSize;
            window.Width -= 180;
            window.Height -= 100;
            await UntilAsync(() => terminal.GridSize.Columns != initial.Columns && terminal.GridSize.Rows != initial.Rows,
                "window_layout");
            var resized = terminal.GridSize;
            await UntilAsync(() => controller.Frame is { } frame && (frame.Columns, frame.Rows) == resized,
                "host_resize");
            await Draw(terminal, frame => (frame.Columns, frame.Rows) == resized &&
                Contains(frame, $"SIZE {resized.Columns}x{resized.Rows}"), () => Send(terminal, "size"));
            report.WriteLine($"PASS window_resize {initial.Columns}x{initial.Rows} -> {resized.Columns}x{resized.Rows}");

            await CheckRecoveryAsync(window, session, report);
            var before = await Draw(terminal, frame => Contains(frame, "TICK 2"),
                () => Send(terminal, "tick"));
            report.WriteLine($"PASS fixture_tick_active offset={before.Offset}");
            await Draw(terminal, frame => frame.Offset > before.Offset && Prompt(frame),
                () => { KeyDown(terminal, Key.C, KeyModifiers.Control); return Task.CompletedTask; });
            await Draw(terminal, frame => Contains(frame, "CTRL-RETURN"),
                () => Send(terminal, "'CTRL'+'-RETURN'"));
            report.WriteLine("PASS routed_ctrl_c stopped_active_fixture and_fresh_shell_output");
            await window.SplitForExitProbeAsync();
            await UntilAsync(() => window.ExitProbePaneCount == 2 && window.ExitProbeTerminal != terminal &&
                window.ExitProbeTerminal.CanWrite, "shell_exit_split_ready");
            await Send(window.ExitProbeTerminal, "exit");
            await UntilAsync(() => window.ExitProbePaneCount == 1 && window.ExitProbeTerminal == terminal &&
                controller.Current?.Id == session.Id, "shell_exit_preserves_sibling");
            report.WriteLine("PASS shell_exit_preserves_sibling");
            await Send(terminal, "exit");
            await UntilAsync(() => controller.Current is null && window.ExitProbeShowsHome,
                "shell_exit_closes_last_screen");
            report.WriteLine("PASS shell_exit_closes_last_screen");
        }
        finally
        {
            if (controller.Current is { } current)
                await controller.CloseAsync(current.Id, current.Epoch);
        }
        // The split has its own controller. Its exit can reach the pane before the
        // main controller's next inventory poll. Let the normal poll do the cleanup.
        var remaining = inventory.Sessions.Count;
        var wait = Stopwatch.StartNew();
        await UntilAsync(() =>
        {
            Require(inventory.Connected && inventory.Generation == host && inventory.Current is null,
                "session_cleanup_owner");
            return inventory.Sessions.Count == 0;
        }, "session_cleanup");
        report.WriteLine($"PASS session_cleanup initial={remaining} wait_ms={wait.ElapsedMilliseconds}");
    }

    private static async Task CheckRecoveryAsync(TerminalWindow window, SessionInfo owner, TextWriter report)
    {
        var terminal = window.Terminal;
        var controller = window.ActiveController;
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(40));
        await using var observer = await SessionClient.OpenAsync(limit.Token);
        var attached = await observer.AttachAsync(owner.Id, limit.Token);
        Require(!attached.CanWrite && attached.Epoch == owner.Epoch && observer.Generation == controller.Generation &&
            observer.OwnerProcessId == controller.OwnerProcessId, "observer_same_owner");
        var alternate = await Draw(terminal, frame => frame.Alternate && Contains(frame, "ALT SCREEN BEGIN"),
            () => Send(terminal, "alt-enter"));

        TextInput(terminal, "overflow");
        await UntilAsync(() => controller.PendingInputs == 0, "queued_overflow");
        var gap = await Draw(terminal, frame => frame.Alternate && frame.Gap && Contains(frame, "OVERFLOW END 262144"), () =>
        {
            var checkpoint = controller.Frame?.Offset ?? -1;
            var clock = Stopwatch.StartNew();
            KeyDown(terminal, Key.Enter);
            // Freeze the UI continuations while the fixture writes and the observer waits for the end.
            var snapshot = Task.Run(() => WaitForOverflowAsync(observer, owner.Id, limit.Token))
                .WaitAsync(Budget).GetAwaiter().GetResult();
            Require(controller.Frame?.Offset == checkpoint, "ui_offset_advanced_during_pause");
            Require(snapshot.Offset - checkpoint > 65536, "overflow_during_pause");
            report.WriteLine($"PASS ui_pause_ms={clock.ElapsedMilliseconds} paused_offset={checkpoint} observed_offset={snapshot.Offset}");
            return Task.CompletedTask;
        });
        const string message = "Some output was missed. Screen restored from the host.";
        Require(window.Notices.Current?.Text == message &&
            window.GetVisualDescendants().OfType<TextBlock>().Any(label => label.Text == message), "gap_status");
        Require(gap.Offset - alternate.Offset > 65536 && gap.Changes is { Length: 0 } &&
            gap.History.SequenceEqual(alternate.History), "gap_snapshot");
        var expected = (await observer.ReadAsync(owner.Id, -1, limit.Token)).Frame!;
        Compare(gap, expected);
        report.WriteLine($"PASS alternate_gap start={alternate.Offset} drawn={gap.Offset} observer={expected.Offset} history={gap.History.Length} runs={gap.Runs.Length}");
        report.WriteLine("PASS gap_status_and_drawn_owner_snapshot");

        var restored = await Draw(terminal, frame => !frame.Alternate && Contains(frame, "ALT SCREEN END"),
            () => Send(terminal, "alt-leave"));
        Require(Contains(restored, $"SIZE {restored.Columns}x{restored.Rows}"), "restore_main_previous_size");
        await Draw(terminal, frame => !frame.Alternate && Contains(frame, "KEY ACK AFTER-GAP"),
            () => Send(terminal, "key AFTER-GAP"));
        report.WriteLine($"PASS main_restored offset={restored.Offset} and_fresh_fixture_ack");
    }

    private static async Task<TerminalFrame> WaitForOverflowAsync(SessionClient client, Guid id, CancellationToken token)
    {
        while (true)
        {
            var response = await client.ReadAsync(id, -1, token);
            if (response.Frame is { Alternate: true } frame && Contains(frame, "OVERFLOW END 262144"))
                return frame;
            await Task.Delay(20, token);
        }
    }

    private static void Compare(TerminalFrame actual, TerminalFrame owner)
    {
        var same = actual.Offset == owner.Offset && actual.Rows == owner.Rows && actual.Columns == owner.Columns &&
            actual.CursorRow == owner.CursorRow && actual.CursorColumn == owner.CursorColumn &&
            actual.CursorVisible == owner.CursorVisible && actual.Alternate == owner.Alternate &&
            actual.ApplicationCursor == owner.ApplicationCursor && actual.BracketedPaste == owner.BracketedPaste &&
            actual.History.SequenceEqual(owner.History) && actual.Runs.Length == owner.Runs.Length;
        Require(same, "drawn_owner_metadata");
        foreach (var (a, b) in actual.Runs.Zip(owner.Runs))
            Require((a with { CellWidths = null }) == (b with { CellWidths = null }) &&
                (a.CellWidths ?? []).SequenceEqual(b.CellWidths ?? []), "drawn_owner_cells");
    }

    private static async Task<TerminalFrame> Draw(TerminalView terminal, Func<TerminalFrame, bool> predicate,
        Func<Task> update) => (await DesktopProbe.DrawAsync(terminal, predicate, update, Budget)).Frame;

    private static string TextAt(TerminalFrame frame, int row) => string.Concat(frame.Runs
        .Where(run => run.Row == row).OrderBy(run => run.Column).Select(run => run.Text));

    private static bool Contains(TerminalFrame frame, string marker) =>
        Enumerable.Range(0, frame.Rows).Any(row => TextAt(frame, row).Normalize().Contains(marker, StringComparison.Ordinal));

    private static bool Prompt(TerminalFrame frame) =>
        TextAt(frame, frame.CursorRow).TrimEnd() is var row && row.StartsWith("PS ", StringComparison.Ordinal) &&
        row.EndsWith('>');

    private static async Task UntilAsync(Func<bool> condition, string stage)
    {
        var clock = Stopwatch.StartNew();
        while (!condition())
        {
            Require(clock.Elapsed < Budget, stage);
            await Task.Delay(15);
        }
    }

    private static Task Send(TerminalView terminal, string line)
    {
        TextInput(terminal, line);
        KeyDown(terminal, Key.Enter);
        return Task.CompletedTask;
    }

    private static void TextInput(TerminalView terminal, string text)
    {
        var input = new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = text };
        terminal.RaiseEvent(input);
        Require(input.Handled, "text_input_unhandled");
    }

    private static void KeyDown(TerminalView terminal, Key key, KeyModifiers modifiers = KeyModifiers.None)
    {
        var input = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers };
        terminal.RaiseEvent(input);
        Require(input.Handled, "key_unhandled");
    }

    private static void Require(bool expected, string stage)
    {
        if (!expected)
            throw new InvalidOperationException(stage);
    }
}

internal sealed partial class TerminalWindow
{
    internal Task SplitForExitProbeAsync() => SplitWorkspaceAsync(WorkspaceAxis.Horizontal);
    internal int ExitProbePaneCount => ActiveLayout?.Panes.Count ?? 0;
    internal TerminalView ExitProbeTerminal => ActiveTerminal;
    internal bool ExitProbeShowsHome => tabs.Views.Count == 0 && tools.Current == WorkspaceToolHost.HomePage;
}
