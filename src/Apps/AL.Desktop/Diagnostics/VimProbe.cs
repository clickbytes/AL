using System.Diagnostics;
using AL.Commands;
using AL.Session.Contracts;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;

namespace AL.Desktop;

internal static class VimProbe
{
    private const string Vim = @"C:\Program Files\Git\usr\bin\vim.exe";
    private const string ReturnMarker = "AL_VIM_RETURN";
    private const string ExpectedText = "alpha\tbeta";

    internal static Window Window(IClassicDesktopStyleApplicationLifetime lifetime, string report)
    {
        lifetime.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var window = new TerminalWindow(diagnostic: true) { ShowActivated = false, ShowInTaskbar = false };
        int exitCode = 1;
        window.Closed += (_, _) => lifetime.Shutdown(exitCode);
        window.Opened += async (_, _) =>
        {
            var controller = window.Controller;
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
            Guid? created = null;
            try
            {
                if (!Guid.TryParse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE"), out var instance) ||
                    instance == Guid.Empty || !File.Exists(Path.Combine(AppContext.BaseDirectory, "AL.SessionProbe.exe")))
                    throw new InvalidOperationException("Vim probe requires an isolated lab host.");
                if (!File.Exists(Vim)) throw new FileNotFoundException("Git for Windows Vim is required.", Vim);
                var scratch = Path.Combine(Path.GetTempPath(), $"al-vim-{Guid.NewGuid():N}");
                Directory.CreateDirectory(scratch);
                var document = Path.Combine(scratch, "probe.txt");
                await controller.StartAsync();
                if (!controller.Connected || controller.Sessions.Count != 0)
                    throw new InvalidOperationException("The isolated lab must start without sessions.");
                await window.NewScreenAsync("cmd", null);
                // The pane of the new screen holds the connection and the writer.
                controller = window.ActiveController;
                var session = controller.Current ?? throw new InvalidOperationException(controller.Message);
                created = session.Id;
                await WaitAsync("CMD prompt", () => controller.CanWrite && AtScreen(controller, run => run.Text.Contains('>')), timeout.Token);
                await SettleSizeAsync(window, timeout.Token);
                await RunAsync(window, session, document, timeout.Token);
                await File.WriteAllLinesAsync(report,
                    ["PASS Routed Vim input, Commands isolation, writer takeover, Tab, and :wq.",
                     $"Session {session.Id}, CMD PID {session.ProcessId}.",
                     $"Exact saved content: {ExpectedText.Replace("\t", "<TAB>", StringComparison.Ordinal)}",
                     $"Document: {document}"], timeout.Token);
                exitCode = 0;
            }
            catch (Exception exception)
            {
                var frame = controller.Frame;
                var diagnostic = frame is null ? "no frame" :
                    $"grid={frame.Columns}x{frame.Rows} bufferName={frame.Runs.Any(run => run.Text.Contains("probe.txt", StringComparison.Ordinal))} " +
                    $"bufferRows={string.Join(',', frame.Runs.Where(run => run.Text.Contains("probe.txt", StringComparison.Ordinal)).Select(run => run.Row))} " +
                    $"view={window.Terminal.GridSize.Columns}x{window.Terminal.GridSize.Rows} " +
                    $"newMarker={frame.Runs.Any(run => run.Text.Contains("[New]", StringComparison.Ordinal))} " +
                    $"writer={controller.CanWrite} cursor={frame.CursorColumn},{frame.CursorRow}";
                try { await File.WriteAllTextAsync(report + ".error.txt", exception + Environment.NewLine + diagnostic); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            finally
            {
                if (controller.ActiveWriter is { } writer && writer.Id == created)
                    await controller.CloseAsync(writer.Id, writer.Epoch);
                window.Close();
            }
        };
        return window;
    }

    private static async Task RunAsync(TerminalWindow window, SessionInfo session, string document, CancellationToken ct)
    {
        var controller = window.ActiveController;
        var terminal = window.Terminal;
        var path = document.Replace('\\', '/');
        terminal.Focus();
        if (File.Exists(document)) throw new InvalidOperationException("Vim probe requires a new file.");
        // The startup [New] message is transient across a resize. Keep the actual buffer name in the status line.
        Type(terminal, $"set \"TERM=xterm-256color\" & \"{Vim}\" -N -u NONE -i NONE -n -c \"set laststatus=2 statusline=%t\" -- \"{path}\" & echo {ReturnMarker}");
        await WaitAsync("CMD command echo", () => controller.Frame is { } echo &&
            string.Concat(echo.Runs.Select(run => run.Text)).Contains(ReturnMarker, StringComparison.Ordinal), ct);
        Press(terminal, Key.Enter);
        await WaitAsync("Vim new buffer status", () => controller.Frame is { } frame &&
            frame.Runs.Where(run => run.Row == frame.Rows - 2).Any(run =>
                run.Text.Trim().Equals("probe.txt", StringComparison.Ordinal)), ct);
        Type(terminal, "ialpha");
        await WaitAsync("Vim insert marker", () => AtScreen(controller, run =>
            run.Row == 0 && run.Text.StartsWith("alpha", StringComparison.Ordinal)), ct);

        Press(terminal, Key.Space, KeyModifiers.Control | KeyModifiers.Shift);
        var commands = window.GetVisualDescendants().OfType<CommandsPanel>().Single();
        if (!commands.IsVisible) throw new InvalidOperationException("Commands did not open over Vim.");
        var input = Named<TextBox>(commands, "CommandsInput");
        var output = Named<TextBlock>(commands, "CommandsOutput");
        var preview = Named<Button>(commands, "PreviewCommand");
        var execute = Named<Button>(commands, "ExecuteCommand");
        Type(input, "INVALID_VIM_COMMAND");
        await WaitAsync("routed Commands text", () => input.Text == "INVALID_VIM_COMMAND" && preview.IsEnabled, ct);
        Click(preview);
        if (output.Text != "Unknown command." || execute.IsEnabled)
            throw new InvalidOperationException($"Unexpected error from Commands: {output.Text}");
        Type(terminal, "OVERLAY_LEAK");
        input.Clear();
        await WaitAsync("Commands input reset", () => !preview.IsEnabled, ct);
        Type(input, CapabilityRegistry.EndSession);
        await WaitAsync("session command text", () => input.Text == CapabilityRegistry.EndSession && preview.IsEnabled, ct);
        Click(preview);
        if (output.Text != $"Run {CapabilityRegistry.EndSession}" || !execute.IsEnabled)
            throw new InvalidOperationException($"Could not prepare session command: {output.Text}");

        await using var other = await Connection.OpenAsync(ct);
        if (other.Generation != controller.Generation)
            throw new InvalidOperationException("Observer connected to a different host generation.");
        var observer = await other.AttachAsync(session.Id, ct);
        if (observer.CanWrite || observer.ProcessId != session.ProcessId)
            throw new InvalidOperationException("The second client did not attach as an observer.");
        var writer = await other.TakeAsync(session.Id, observer.Epoch, ct);
        try
        {
            await WaitAsync("writer change", () => controller.Current is { CanWrite: false } now &&
                now.Id == session.Id && now.Epoch == writer.Epoch, ct);
            const string expired = "Terminal control changed. Reopen the AL command console to select the current target.";
            if (execute.IsEnabled || output.Text != expired)
                throw new InvalidOperationException($"Prepared action survived the writer change: {output.Text}");
            Click(execute);
            if (execute.IsEnabled || output.Text != expired || controller.Current?.Id != session.Id)
                throw new InvalidOperationException($"Unexpected stale Commands result: {output.Text}");
            Press(input, Key.Escape);
            if (commands.IsVisible || !terminal.IsFocused)
                throw new InvalidOperationException("Escape did not restore terminal focus.");
            Type(terminal, "OBSERVER_LEAK");
            await controller.TakeAsync();
            await WaitAsync("writer reacquired", () => controller.CanWrite && controller.Current is { } restored &&
                restored.Id == session.Id && restored.ProcessId == session.ProcessId && restored.Epoch > writer.Epoch, ct);
        }
        finally
        {
            if (controller.Current?.Epoch == writer.Epoch && !controller.CanWrite)
            {
                using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                try { await other.CloseAsync(writer.Id, writer.Epoch, cleanup.Token); }
                catch (Exception exception) when (exception is OperationCanceledException or InvalidOperationException or IOException) { }
            }
        }

        Press(terminal, Key.Tab);
        Type(terminal, "beta");
        await WaitAsync("continued Vim insert", () => AtScreen(controller, run => run.Row == 0 &&
            run.Text.StartsWith("alpha", StringComparison.Ordinal) && run.Text.Contains("beta", StringComparison.Ordinal)), ct);
        Press(terminal, Key.Escape);
        Type(terminal, ":wq");
        Press(terminal, Key.Enter);
        await WaitAsync("return to CMD", () => AtScreen(controller, run => run.Text.Trim() == ReturnMarker), ct);
        var saved = await File.ReadAllTextAsync(document, ct);
        if (saved != ExpectedText + "\n" && saved != ExpectedText + "\r\n")
            throw new InvalidOperationException($"Vim saved unexpected content: {saved}");
    }

    // A new session changes the layout of the window, and its new size reaches the terminal a moment later. Vim can miss a
    // size that changes while it starts, and would then draw its status line on another row.
    private static async Task SettleSizeAsync(TerminalWindow window, CancellationToken ct)
    {
        var settled = Stopwatch.StartNew();
        var last = window.Terminal.GridSize;
        await WaitAsync("settled terminal size", () =>
        {
            var view = window.Terminal.GridSize;
            if (view != last || window.ActiveController.Frame is not { } frame || (frame.Columns, frame.Rows) != view) settled.Restart();
            last = view;
            return settled.ElapsedMilliseconds >= 500;
        }, ct);
    }

    private static bool AtScreen(SessionController controller, Func<TerminalRun, bool> predicate) =>
        controller.Frame?.Runs.Any(predicate) == true;

    private static T Named<T>(Control parent, string name) where T : Control =>
        parent.GetLogicalDescendants().OfType<T>().Single(control => control.Name == name);

    private static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void Press(Control source, Key key, KeyModifiers modifiers = KeyModifiers.None) =>
        source.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers });

    private static void Type(Control source, string text) =>
        source.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = text });

    private static async Task WaitAsync(string stage, Func<bool> ready, CancellationToken ct)
    {
        try { while (!ready()) await Task.Delay(20, ct); }
        catch (OperationCanceledException exception)
        {
            throw new TimeoutException($"Timed out waiting for {stage}.", exception);
        }
    }
}
