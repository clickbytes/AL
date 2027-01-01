using AL.Session.Client;
using AL.Session.Contracts;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using static AL.Desktop.ProbeSteps;

namespace AL.Desktop;

/// <summary>
/// A split in the terminal window: focus, input and the overlays that must not type into the other terminal.
/// </summary>
internal static partial class TerminalSessionProbe
{
    internal static async Task<string> CheckAsync(SessionClient client, string path, CancellationToken token)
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
            await WaitAsync(() => window.ActiveController is
                { Busy: false, Current: { Exited: false, CanWrite: true }, Frame: not null }, "main window initial shell", token);
            var lead = Panes(window).Single();
            var first = lead.Controller.Current!;
            var palette = window.GetVisualDescendants().OfType<CommandPalette>().Single();
            Click(Named<Button>(window, "OpenCommandPalette"));
            Require(palette.IsVisible, "main window command palette opens");
            var search = palette.GetVisualDescendants().OfType<TextBox>().Single();
            search.Text = "Split right";
            await WaitAsync(() => palette.GetVisualDescendants().OfType<ListBox>().Single().Items.Count == 1,
                "main window exposes split command", token);
            Require(!palette.GetVisualDescendants().Any(control => control.Name == "PaletteResultUnavailable"),
                "main window can split");
            search.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });

            var firstTerminal = lead.Terminal;
            await WaitAsync(() => Panes(window).SingleOrDefault(view => view != lead) is { } pane && pane.Controller.CanWrite &&
                pane.Controller.Frame is not null && pane.Terminal.IsFocused &&
                pane.TranslatePoint(default, window) is { } right && firstTerminal.TranslatePoint(default, window) is { } left &&
                right.X > left.X, "main window split geometry, writer, and focus", token,
                () => $"first focus={firstTerminal.IsFocused} position={firstTerminal.TranslatePoint(default, window)} " +
                    $"status={lead.Controller.Message} panes={Describe(window)}");
            var rightPane = Panes(window).Single(view => view != lead);
            var second = rightPane.Controller.Current!;
            Require(second.Id != first.Id && second.ProcessId > 0 && first.ProcessId > 0 &&
                second.ProcessId != first.ProcessId, "main window has two independent processes");

            var rightMarker = second.Shell is "pwsh" or "powershell" ? "G2-RIGHT-ŻÓŁĆ" : "G2-RIGHT";
            await SendShellMarkerAsync(rightPane.Terminal, rightPane.Controller, rightMarker, token);
            Require(Press(rightPane.Terminal, Key.Left, KeyModifiers.Alt), "main window focus left handled");
            await WaitAsync(() => firstTerminal.IsFocused && !rightPane.Terminal.IsFocused, "main window focuses left terminal", token);
            var leftMarker = first.Shell is "pwsh" or "powershell" ? "G2-LEFT-ŹRÓDŁO" : "G2-LEFT";
            await SendShellMarkerAsync(firstTerminal, lead.Controller, leftMarker, token);

            Require(!ContainsLine(lead.Controller.Frame, rightMarker) && !ContainsLine(rightPane.Controller.Frame, leftMarker),
                "main window dispatches input to the focused terminal only");
            var sessions = await client.ListAsync(token);
            Require(sessions.Length == 2 && sessions.Any(item => SameProcess(item, first)) &&
                sessions.Any(item => SameProcess(item, second)), "main window retains both live shell identities");
            PreviewSteps.Capture(window, Path.ChangeExtension(path, "split.png"));
            await CheckEditorsAsync(window, path, lead, rightPane, rightMarker, token);
            await CheckFullSessionAsync(window, client, path, first, second, token);
            return $"full_session=1/2/5/4 move_return=true menu_maximize=true catalog_roundtrip=true dynamic_screen_row=true maximize=true cross_screen_input=isolated main_split=true main_focus=true main_input=isolated main_first_pid={first.ProcessId} main_second_pid={second.ProcessId}";
        }
        finally
        {
            if (window.IsVisible) window.Close();
            await closed.Task.WaitAsync(TimeSpan.FromSeconds(60));
            await CleanupAsync(client);
        }
    }

    private static async Task CheckEditorsAsync(TerminalWindow window, string path, Pane lead, Pane right,
        string marker, CancellationToken token)
    {
        const KeyModifiers chord = KeyModifiers.Control | KeyModifiers.Shift;
        var left = lead.Terminal;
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
        PreviewSteps.Capture(window, Path.ChangeExtension(path, "find-right.png"));
        search.Dismiss();
        Require(Press(right.Terminal, Key.Space, chord), "open Commands in right pane");
        var panel = window.GetVisualDescendants().OfType<CommandsPanel>().Single();
        var prompt = Named<TextBox>(panel, "CommandsInput");
        await right.Terminal.DispatchInputAsync("echo V4-ALC-LEAK\r");
        prompt.Text = AL.Commands.CapabilityRegistry.FontSize + " = 19";
        var preview = Named<Button>(panel, "PreviewCommand");
        var execute = Named<Button>(panel, "ExecuteCommand");
        await WaitAsync(() => preview.IsEnabled, "preview ready", token);
        Click(preview);
        Require(execute.IsEnabled, "preview before target change");
        var sizes = (left.TerminalFontSize, right.Terminal.TerminalFontSize);
        left.Focus();
        await WaitAsync(() => !execute.IsEnabled, "stale preview rejected", token);
        Click(execute);
        Require(sizes == (left.TerminalFontSize, right.Terminal.TerminalFontSize), "stale command never changes font");
        window.UpdateLayout();
        PreviewSteps.Capture(window, Path.ChangeExtension(path, "commands-denied.png"));
        panel.Dismiss();
        Require(left.IsFocused, "dismissal preserves new focus");
        var footer = Named<TextBlock>(window, "WorkspaceInputTarget");
        Require(!footer.IsVisible && lead.Controller.CanWrite, "restored terminal destination");
        await SendShellMarkerAsync(left, lead.Controller, "V4-LEFT-OK", token);
        Require(Press(left, Key.Right, KeyModifiers.Alt), "focus right after Commands");
        await SendShellMarkerAsync(right.Terminal, right.Controller, "V4-RIGHT-OK", token);
        foreach (var frame in new[] { lead.Controller.Frame, right.Controller.Frame })
            Require(!ContainsLine(frame, "V4-FIND-LEAK") && !ContainsLine(frame, "V4-ALC-LEAK"),
                "overlays isolate both terminals");
    }

    private static async Task SendShellMarkerAsync(TerminalView terminal, SessionController controller, string marker,
        CancellationToken token)
    {
        await terminal.DispatchInputAsync($"echo {marker}\r");
        await WaitAsync(() => ContainsLine(controller.Frame, marker), $"shell printed {marker}", token);
    }
}
