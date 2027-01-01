using AL.Session.Client;
using AL.Session.Contracts;
using Avalonia.Controls;
using Avalonia.Input;
using static AL.Desktop.ProbeSteps;

namespace AL.Desktop;

/// <summary>Two shells side by side, each with a read-only copy below it: who may type, and what the others see.</summary>
internal static class PaneControlProbe
{
    internal static async Task<string> CheckAsync(SessionClient client, CancellationToken token)
    {
        TerminalWindow? window = null;
        try
        {
            var first = await FixtureAsync(client, "A", token);
            var second = await FixtureAsync(client, "B", token);
            window = await OpenSplitAsync(client.Generation, WorkspaceContext.Create(), TerminalTheme.Carbon,
                first, second, token);
            var topLeft = Panes(window).Single(p => p.Controller.Current?.Id == first.Id);
            var topRight = Panes(window).Single(p => p.Controller.Current?.Id == second.Id);
            var bottomLeft = await CopyBelowAsync(window, topLeft, first, token);
            var bottomRight = await CopyBelowAsync(window, topRight, second, token);
            await WaitAsync(() => GridIsReady(window, topLeft, topRight, bottomLeft, bottomRight),
                "render 2x2 geometry", token, () => Describe(window));
            Require(Panes(window).All(pane => !pane.Controller.CanWrite), "duplicates start as observers");

            await TakeAsync(bottomLeft, token);
            var firstEpoch = bottomLeft.Controller.Current!.Epoch;
            await TakeAsync(topLeft, token);
            await WaitAsync(() => bottomLeft.Controller.Current is { CanWrite: false } before &&
                before.Epoch == firstEpoch + 1 && topLeft.Terminal.CanWrite, "writer downgrade reaches duplicate", token);

            await SendKeyMarkerAsync(topLeft, "WORKSPACE-LEFT", token);
            await WaitAsync(() => Contains(bottomLeft.Controller.Frame, "KEY ACK WORKSPACE-LEFT"),
                "first observer receives output", token);
            Require(!Contains(topRight.Controller.Frame, "KEY ACK WORKSPACE-LEFT"), "independent session");
            await TakeAsync(topRight, token);
            await SendKeyMarkerAsync(topRight, "WORKSPACE-RIGHT", token);
            await WaitAsync(() => Contains(bottomRight.Controller.Frame, "KEY ACK WORKSPACE-RIGHT"),
                "second observer receives output", token);
            Require(!Contains(topLeft.Controller.Frame, "KEY ACK WORKSPACE-RIGHT"), "input stays in selected session");

            await FocusAsync(topRight, token);
            var destination = Position(window, bottomRight);
            await PaletteAsync(window, "Swap pane with the next one", token);
            await WaitAsync(() => Position(window, topRight) == destination, "swap changes position", token,
                () => Describe(window));
            Require(Panes(window).Count == 4 && Attached(topRight, second) && topRight.Terminal.CanWrite,
                "the swapped pane keeps its terminal and control");

            await FocusAsync(topRight, token);
            await PaletteAsync(window, "Move to background", token);
            await WaitAsync(() => Panes(window).Count == 3 && !Panes(window).Contains(topRight),
                "the moved pane leaves the screen", token, () => Describe(window));
            Require((await client.ListAsync(token)).Any(session => SameProcess(session, second)) &&
                Attached(bottomRight, second), "the shell and its other view stay");
            return $"grid=2x2 panes=4 sessions=2 duplicate_observers=2 first_pid={first.ProcessId} " +
                $"second_pid={second.ProcessId} writer_epoch={firstEpoch + 1} input=isolated swap=true background=true";
        }
        finally
        {
            if (window is not null) await CloseAsync(window, "control checks");
            await CleanupAsync(client);
        }
    }

    private static async Task<SessionInfo> FixtureAsync(SessionClient client, string tag, CancellationToken token)
    {
        var session = await client.CreateAsync("cmd", 96, 25, token);
        await client.WriteAsync(session.Id, session.Epoch, $".\\TerminalFixture.exe {tag}\r", token);
        while (!Contains((await client.ReadAsync(session.Id, -1, token)).Frame, $"FIXTURE READY token={tag}"))
            await Task.Delay(25, token);
        return session;
    }

    private static async Task<WorkspacePaneView> CopyBelowAsync(TerminalWindow window, WorkspacePaneView source,
        SessionInfo session, CancellationToken token)
    {
        await FocusAsync(source, token);
        var previous = Panes(window);
        await PaletteAsync(window, $"Show read-only copy below {session.ProcessId}", token);
        await WaitAsync(() => Panes(window).Count == previous.Count + 1 &&
            Panes(window).Except(previous).SingleOrDefault() is { } added && Observes(added, session),
            $"a read-only copy of shell {session.ProcessId}", token, () => Describe(window));
        return Panes(window).Except(previous).Single();
    }

    private static async Task TakeAsync(WorkspacePaneView pane, CancellationToken token)
    {
        Click(FindButton(pane, "Take control"));
        await WaitAsync(() => pane.Terminal.CanWrite, "acquire pane writer", token);
    }

    private static async Task SendKeyMarkerAsync(WorkspacePaneView pane, string marker, CancellationToken token)
    {
        pane.Terminal.RaiseEvent(new TextInputEventArgs { RoutedEvent = InputElement.TextInputEvent, Text = $"key {marker}" });
        Press(pane.Terminal, Key.Enter);
        await WaitAsync(() => Contains(pane.Controller.Frame, $"KEY ACK {marker}"), $"routed marker {marker}", token);
    }

    private static bool Attached(WorkspacePaneView pane, SessionInfo expected) =>
        pane.Controller.Current is { } current && current.Id == expected.Id &&
        current.ProcessId == expected.ProcessId && pane.Controller.Frame is not null;

    private static bool GridIsReady(Window window, WorkspacePaneView topLeft, WorkspacePaneView topRight,
        WorkspacePaneView bottomLeft, WorkspacePaneView bottomRight)
    {
        var (tl, tr, bl, br) = (Position(window, topLeft), Position(window, topRight),
            Position(window, bottomLeft), Position(window, bottomRight));
        return tl.X < tr.X && bl.X < br.X && tl.Y < bl.Y && tr.Y < br.Y &&
            Math.Abs(tl.X - bl.X) < 2 && Math.Abs(tr.X - br.X) < 2 &&
            Math.Abs(tl.Y - tr.Y) < 2 && Math.Abs(bl.Y - br.Y) < 2;
    }
}
