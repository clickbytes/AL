using AL.Session.Client;
using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using static AL.Desktop.ProbeSteps;
using Avalonia;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace AL.Desktop;

internal static class SnapshotSessions
{
    internal static HashSet<(Guid Id, int ProcessId, long Epoch, bool CanWrite)> LiveTerminalIdentities(SessionInfo[] sessions) =>
        sessions.Where(session => !session.Exited)
            .Select(session => (session.Id, session.ProcessId, session.Epoch, session.CanWrite)).ToHashSet();

    // What the desktop shows is read from Windows: Avalonia counts a hidden session window as open.
    internal static async Task CheckSessionTabsAsync(string path, CancellationToken token)
    {
        await using var client = await SessionClient.OpenAsync(token);
        Require((await client.ListAsync(token)).Length == 0, "Session tabs start with an empty host");
        var lifetime = (IClassicDesktopStyleApplicationLifetime)Application.Current!.ApplicationLifetime!;
        var before = lifetime.Windows.ToHashSet();
        TerminalWindow[] Open() => lifetime.Windows.OfType<TerminalWindow>().Where(w => !before.Contains(w)).ToArray();
        TerminalWindow[] Seen() => Open().Where(w => WindowExchange.PlaceOf(w) is not null).ToArray();
        static string[] Tabs(TerminalWindow window) => window.GetVisualDescendants().OfType<Button>()
            .Select(button => button.Name).OfType<string>().Where(name => name.StartsWith("FullSessionTab_"))
            .Select(name => name["FullSessionTab_".Length..]).ToArray();
        static string Key(TerminalWindow window) => window.Workspace.Id.ToString("N");
        async Task SwitchAsync(TerminalWindow from, TerminalWindow to, string what)
        {
            var place = WindowExchange.PlaceOf(from);
            Click(Named<Button>(from, $"FullSessionTab_{Key(to)}"));
            Require(Seen().SequenceEqual([to]) && WindowExchange.PlaceOf(to) == place && to.WindowState == from.WindowState,
                $"Switching keeps one window in one place: {what}");
            await WaitAsync(() => to.IsActive && to.Terminal.IsFocused, $"The session that shows has the keys: {what}", token);
        }
        try
        {
            var home = new TerminalWindow(diagnostic: true);
            home.Show();
            await home.Controller.StartAsync();
            var first = await CreateSessionAsync(home, "Tab one", token);
            await WaitAsync(() => !Open().Contains(home), "A window with Home only is replaced", token);
            Require(Seen().SequenceEqual([first]), "One window after the first session");

            var place = WindowExchange.PlaceOf(first);
            var second = await CreateSessionAsync(first, "Tab two", token);
            Require(Seen().SequenceEqual([second]) && WindowExchange.PlaceOf(second) == place,
                "A new session takes the place of the one before it");
            Require(Tabs(second).SequenceEqual([Key(first), Key(second)]) && Tabs(first).SequenceEqual(Tabs(second)),
                "Both sessions are tabs of the window");
            second.UpdateLayout();
            PreviewSteps.Capture(second, Path.ChangeExtension(path, "one-window.png"));
            var live = LiveTerminalIdentities(await client.ListAsync(token));

            await SwitchAsync(second, first, "normal");
            first.WindowState = WindowState.Maximized;
            await WaitAsync(() => WindowExchange.PlaceOf(first) is { Maximized: true }, "Maximized session window", token);
            await SwitchAsync(first, second, "maximized");
            ((WindowPlace)second.Context.Place).TakeState(WindowState.FullScreen);
            await SwitchAsync(second, first, "full screen");
            ((WindowPlace)first.Context.Place).TakeState(WindowState.Maximized);
            await SwitchAsync(first, second, "maximized after full screen");
            second.WindowState = WindowState.Normal;
            await WaitAsync(() => WindowExchange.PlaceOf(second) is { Maximized: false }, "Normal session window", token);
            await SwitchAsync(second, first, "normal after maximized");
            Require(live.SetEquals(LiveTerminalIdentities(await client.ListAsync(token))) &&
                first.ActiveController.CanWrite && second.ActiveController.CanWrite, "Switching keeps every terminal and its writer");

            // Second is hidden here.
            second.MoveToOwnFrame();
            Require(Seen().Length == 2 && Tabs(first).SequenceEqual([Key(first)]) && Tabs(second).SequenceEqual([Key(second)]),
                "A session moves to a window of its own");

            var third = await CreateSessionAsync(second, "Tab three", token);
            Require(Seen().Length == 2 && WindowExchange.PlaceOf(second) is null, "The third session joins its own window");
            Click(third.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "CloseSession" &&
                button.GetVisualAncestors().OfType<Control>().Any(row => row.GetVisualDescendants().OfType<Button>()
                    .Select(item => item.Name).OfType<string>().Where(name => name.StartsWith("FullSessionTab_"))
                    .SequenceEqual([$"FullSessionTab_{Key(third)}"]))));
            await WaitAsync(() => !Open().Contains(third), "The tab of the third session closes", token);
            Require(WindowExchange.PlaceOf(second) is not null && Tabs(second).SequenceEqual([Key(second)]),
                "The session used before it shows again");

            var last = await CreateSessionAsync(second, "Tab four", token);
            Click(Named<Button>(last, "CloseWindow"));
            await WaitAsync(() => Open().SequenceEqual([first]), "Closing the window closes all of its sessions", token);
            foreach (var closed in new[] { second, last })
                Require(WorkspaceStorage.Open().Latest(closed.Workspace.Id) is { } saved && saved.Windows.Single().Tabs.Length == 1,
                    "Each closed session keeps its layout");
            await CloseAsync(first, "Session tabs: first window");
            Require((await client.ListAsync(token)).Count(session => !session.Exited) == 4, "Closing windows ends no terminal");
        }
        finally
        {
            foreach (var window in lifetime.Windows.Where(w => !before.Contains(w)).Reverse().ToArray())
                await CloseAsync(window, "Session tabs cleanup");
            await CleanupAsync(client);
        }
    }

    /// <summary>Creates a named session from the Sessions page of a window, and waits for its terminal.</summary>
    internal static async Task<TerminalWindow> CreateSessionAsync(TerminalWindow from, string name, CancellationToken token)
    {
        var lifetime = (IClassicDesktopStyleApplicationLifetime)Application.Current!.ApplicationLifetime!;
        var known = lifetime.Windows.ToHashSet();
        Click(Named<Button>(from, "OpenCommandPalette"));
        var input = Named<TextBox>(from, "PaletteInput");
        var results = Named<ListBox>(from, "PaletteResults");
        input.Text = "Open session…";
        await WaitAsync(() => input.IsEffectivelyVisible && results.ItemCount == 1, $"{name}: catalog command", token);
        input.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        await WaitAsync(() => from.GetVisualDescendants().OfType<Button>().Any(item =>
            item.Name == "NewFullSession" && item.IsEffectivelyVisible && item.IsEffectivelyEnabled), $"{name}: new session", token);
        Click(Named<Button>(from, "NewFullSession"));
        await WaitAsync(() => ProbeDialog(from, "New session") is not null, $"{name}: name dialog", token);
        var dialog = ProbeDialog(from, "New session")!;
        Named<TextBox>(dialog, "WorkspaceSnapshotName").Text = name;
        await WaitAsync(() => Named<Button>(dialog, "SaveWorkspaceSnapshot").IsEffectivelyEnabled, $"{name}: valid name", token);
        Click(Named<Button>(dialog, "SaveWorkspaceSnapshot"));
        TerminalWindow? Created() => lifetime.Windows.OfType<TerminalWindow>().SingleOrDefault(w => !known.Contains(w));
        await WaitAsync(() => Created() is { } w && !w.ActiveController.Busy && w.ActiveController.CanWrite &&
            w.CaptureMainWindow()?.Tabs.Length == 1, $"{name}: one live default shell", token);
        return Created()!;
    }
}
