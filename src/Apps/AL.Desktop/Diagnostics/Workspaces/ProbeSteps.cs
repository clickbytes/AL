using AL.Session.Client;
using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace AL.Desktop;

/// <summary>The steps of a person that the probes of the terminal window share.</summary>
internal static class ProbeSteps
{
    internal static void Require(bool condition, string checkpoint)
    {
        if (!condition) throw new InvalidOperationException(checkpoint);
    }

    internal static async Task WaitAsync(Func<bool> ready, string checkpoint, CancellationToken token,
        Func<string>? details = null)
    {
        try { while (!ready()) await Task.Delay(25, token); }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            throw new TimeoutException(details is null ? checkpoint : $"{checkpoint}: {details()}");
        }
    }

    internal static List<Pane> Panes(Window window) =>
        window.GetVisualDescendants().OfType<Pane>().ToList();

    internal static bool Observes(Pane pane, SessionInfo expected) =>
        pane.Controller.Current is { CanWrite: false } current && current.Id == expected.Id &&
        current.ProcessId == expected.ProcessId && pane.Controller.Frame is not null;

    internal static Control? ProbeDialog(Window window, string title)
    {
        var host = AlDialogHost.For(window);
        return host.Title == title ? host.Surface : null;
    }

    internal static Button FindButton(Control window, string label) =>
        window.GetVisualDescendants().OfType<Button>().Single(button => WorkspaceButtonStyle.GetCaption(button.Content) == label);

    internal static T Named<T>(Control window, string name) where T : Control =>
        window.GetVisualDescendants().OfType<T>().SingleOrDefault(control => control.Name == name)
        ?? throw new InvalidOperationException($"Missing {typeof(T).Name} {name} in {window.GetType().Name}.");

    internal static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    internal static bool Press(TerminalView terminal, Key key, KeyModifiers modifiers = KeyModifiers.None)
    {
        var args = new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = key, KeyModifiers = modifiers };
        terminal.RaiseEvent(args);
        return args.Handled;
    }

    private static IEnumerable<string> Lines(TerminalFrame? frame) => frame?.Runs.GroupBy(run => run.Row)
        .Select(row => string.Concat(row.OrderBy(run => run.Column).Select(run => run.Text))) ?? [];

    internal static bool Contains(TerminalFrame? frame, string expected) =>
        Lines(frame).Any(line => line.Contains(expected, StringComparison.Ordinal));

    internal static bool ContainsLine(TerminalFrame? frame, string expected) =>
        Lines(frame).Any(line => line.Trim() == expected);

    internal static bool SameProcess(SessionInfo current, SessionInfo opened) =>
        !current.Exited && current.Id == opened.Id && current.ProcessId == opened.ProcessId;

    internal static Point Position(Window window, Pane pane) =>
        pane.TranslatePoint(default, window) ?? default;

    internal static string Describe(Window window) => string.Join("; ", Panes(window).Select(pane =>
        $"session={pane.Controller.Current?.Id:N} position={Position(window, pane)} " +
        $"focused={pane.Terminal.IsFocused} writer={pane.Terminal.CanWrite} border={pane.BorderBrush}"));

    internal static async Task FocusAsync(Pane pane, CancellationToken token)
    {
        pane.FocusTerminal();
        await WaitAsync(() => pane.Terminal.IsFocused, "the pane takes the focus", token);
    }

    /// <summary>A window restored with two terminals side by side, the second one active.</summary>
    internal static async Task<TerminalWindow> OpenSplitAsync(Guid generation, WorkspaceContext workspace,
        TerminalTheme theme, SessionInfo first, SessionInfo second, CancellationToken token)
    {
        var left = new WorkspacePaneSnapshot(Guid.NewGuid(), "cmd", Session: new(generation, first.Id));
        var right = new WorkspacePaneSnapshot(Guid.NewGuid(), "cmd", Session: new(generation, second.Id));
        var tab = new WorkspaceTabSnapshot(Guid.NewGuid(), right.Id,
            new WorkspaceSplitSnapshot(Guid.NewGuid(), WorkspaceSplitAxis.Horizontal, 50, left, right));
        var saved = new WorkspaceWindowSnapshot(Guid.NewGuid(), WorkspaceWindowMode.Normal, theme.Name, tab.Id, [tab]);
        var planned = new[] { left, right }.Select(pane =>
            new WorkspacePaneRestore(pane.Id, "cmd", WorkspaceRestoreStatus.AttachAvailable, pane.Session)).ToArray();
        var window = await TerminalWindow.OpenRestoredMainWindowAsync(saved, planned, workspace);
        await WaitAsync(() => Panes(window).Count == 2 && Panes(window).Any(p => Observes(p, first)) &&
            Panes(window).Any(p => Observes(p, second)), "open both terminals side by side", token);
        return window;
    }

    // The window can change between opening the palette and choosing. AL says so then, and a person tries again.
    internal static async Task PaletteAsync(TerminalWindow window, string query, CancellationToken token)
    {
        Notice? Refusal() => window.Notices.History.FirstOrDefault(notice => notice.Text == CommandAvailability.Outdated);
        for (var attempt = 1; ; attempt++)
        {
            var before = Refusal();
            await ChooseCommandAsync(window, query, token);
            if (ReferenceEquals(Refusal(), before)) return;
            Require(attempt < 3, $"the window keeps changing before {query}");
        }
    }

    private static async Task ChooseCommandAsync(TerminalWindow window, string query, CancellationToken token)
    {
        var palette = window.GetVisualDescendants().OfType<CommandPalette>().Single();
        // The pane can accept input before the preceding palette action has finished.
        await WaitAsync(() => !palette.IsRunning, $"previous command finished before {query}", token);
        Click(Named<Button>(window, "OpenCommandPalette"));
        Require(palette.IsVisible, $"open palette for {query}");
        var search = palette.GetVisualDescendants().OfType<TextBox>().Single();
        search.Text = query;
        var results = palette.GetVisualDescendants().OfType<ListBox>().Single();
        var selected = -1;
        await WaitAsync(() =>
        {
            var exact = results.Items.OfType<ListBoxItem>().Where(row =>
                row.GetVisualDescendants().OfType<TextBlock>().Any(label =>
                    label.Name == "PaletteResultTitle" && string.Equals(
                        label.Text?.Replace(" · ", " ", StringComparison.Ordinal), query, StringComparison.OrdinalIgnoreCase)))
                .ToArray();
            if (exact.Length == 1) selected = results.Items.IndexOf(exact[0]);
            else if (results.Items.Count == 1) selected = 0;
            return selected >= 0;
        }, $"unique command {query}", token, () => $"found {results.Items.Count}");
        results.SelectedIndex = selected;
        search.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        await WaitAsync(() => !palette.IsVisible && !((IWorkspaceWindow)window).IsChangingLayout &&
            !window.Controller.Busy, $"command {query}", token);
    }

    // Home comes when the window knows that it has no screen.
    internal static async Task<Button> HomeStartAsync(TerminalWindow window, CancellationToken token)
    {
        Button? start = null;
        await WaitAsync(() => (start = window.GetVisualDescendants().OfType<Button>().SingleOrDefault(button =>
                button.Name == "HomeNewTerminal")) is { IsEffectivelyEnabled: true, IsEffectivelyVisible: true },
            "Home offers a new terminal", token);
        return start!;
    }

    internal static async Task CloseAsync(Window window, string checkpoint = "snapshot cleanup")
    {
        if (!window.IsVisible) return;
        var closed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        void Complete(object? sender, EventArgs args) => closed.TrySetResult();
        window.Closed += Complete;
        try
        {
            window.Close();
            await closed.Task.WaitAsync(TimeSpan.FromSeconds(60));
        }
        catch (TimeoutException failure)
        {
            throw new TimeoutException($"{checkpoint}: {window.GetType().Name} did not close.", failure);
        }
        finally { window.Closed -= Complete; }
    }

    internal static async Task CleanupAsync(SessionClient client)
    {
        using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var token = cleanup.Token;
        foreach (var session in await client.ListAsync(token))
        {
            var attached = await client.AttachAsync(session.Id, token);
            var writer = attached.CanWrite ? attached : await client.TakeAsync(attached.Id, attached.Epoch, token);
            await client.CloseAsync(writer.Id, writer.Epoch, token);
        }
        Require((await client.ListAsync(token)).Length == 0, "test shells cleaned up");
    }
}
