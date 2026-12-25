using AL.Session.Client;
using AL.Workspaces;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace AL.Desktop;

internal static partial class WorkspaceSnapshotProbe
{
    private static async Task CheckExplorerAsync(string path, CancellationToken token)
    {
        await using var client = await SessionClient.OpenAsync(token);
        Require((await client.ListAsync(token)).Length == 0, "Explorer starts with an empty isolated host");
        var window = new TerminalWindow(diagnostic: true) { Width = 1280, Height = 720 };
        try
        {
            window.Show();
            await window.Controller.StartAsync();
            for (var n = 1; n <= 8; n++)
            {
                // The window refuses a new screen, with a notice, until the one before it is ready.
                await WaitAsync(() => window.CanLaunch, $"Explorer is ready for screen {n}", token);
                window.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.T,
                    KeyModifiers = KeyModifiers.Control | KeyModifiers.Shift });
                await WaitAsync(() => !window.Controller.Busy && window.Controller.CanWrite &&
                    window.CaptureMainWindow()?.Tabs.Length == n, $"Explorer creates screen {n}", token);
            }
            var live = await client.ListAsync(token);
            Require(live.Length == 8 && live.Select(t => t.ProcessId).Distinct().Count() == 8, "eight distinct terminal processes");
            Click(Named<Button>(window, "ToggleSessionOverview"));
            window.UpdateLayout();
            var tree = Named<StackPanel>(window, "OverviewScreens");
            Button[] Rows(string prefix) => tree.GetVisualDescendants().OfType<Button>()
                .Where(b => b.Name?.StartsWith(prefix) == true).ToArray();
            Require(Rows("OverviewScreen_").Length == 8 && Rows("OverviewPane_").Length == 1, "eight screens, one expanded");
            await WaitAsync(() => window.Terminal.SearchFrame is not null, "Explorer terminal frame", token);
            window.UpdateLayout();
            PreviewProbe.Capture(window, Path.ChangeExtension(path, "eight.png"));
            var old = window.Controller.Current!.Id;
            Click(Rows("OverviewScreen_")[0]);
            await WaitAsync(() => window.Controller.Current is { } current && current.Id != old &&
                !window.Controller.Busy && window.Terminal.IsFocused, "Explorer activates first screen", token);
            Require(Rows("OverviewPane_").Length == 1 && (await client.ListAsync(token)).Length == 8,
                "previous automatic branch collapses without process creation");
            await CheckArchiveAsync(window, token);
            await CheckFolderAsync(window, token);
            await WaitAsync(() => Named<TextBlock>(window, "PaneFolder").Text == Path.GetPathRoot(AppContext.BaseDirectory) &&
                Reading("HeaderCpu").Contains('%') && Reading("HeaderMemory").Contains('B'),
                "Live footer shows the folder, and the pane header shows CPU and memory", token);
            string Reading(string name) => window.GetVisualDescendants().OfType<TextBlock>()
                .FirstOrDefault(label => label.Name == name && label.IsEffectivelyVisible)?.Text ?? "";
            PreviewProbe.Capture(window, Path.ChangeExtension(path, "footer.png"));
            await CheckBudgetsAsync(window, path, token);
        }
        finally
        {
            await CloseAsync(window, "Explorer cleanup");
            await CleanupAsync(client);
        }
    }

    private static async Task CheckFolderAsync(TerminalWindow window, CancellationToken token)
    {
        var owner = window.Controller;
        if (!Guid.TryParse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE"), out var instance) ||
            instance == Guid.Empty || owner.Current is not { CanWrite: true } session)
            throw new InvalidOperationException("Folder check requires an isolated writer.");
        var link = new WorkspaceSessionLink(owner.Generation, session.Id);
        // A short, fixed prompt also fits the narrow screen used by the probe.
        var root = Path.GetPathRoot(AppContext.BaseDirectory)!;
        var change = session.Shell == "cmd" ? "cd /d " : "cd ";
        await owner.WriteAsync(change + root + "\r", session.Id, session.Epoch);
        await WaitAsync(() => string.Equals(TerminalFolders.Suggest(session.Shell, owner.Frame), root,
            StringComparison.OrdinalIgnoreCase), "Isolated shell reaches drive root", token);
        var saved = await window.SaveMainSnapshotAsync(WorkspaceSnapshotKind.Automatic, null);
        Require(saved.Id is not null && string.Equals(await TerminalFolders.ResolveAsync(link, ""), root,
            StringComparison.OrdinalIgnoreCase), "Automatic folder saved from a live shell");
    }

    private static async Task CheckNewSessionAsync(string path, CancellationToken token)
    {
        await using var client = await SessionClient.OpenAsync(token);
        Require((await client.ListAsync(token)).Length == 0, "P1 starts with an empty host");
        Require(Guid.TryParse(Environment.GetEnvironmentVariable("AL_SESSION_INSTANCE"), out var isolated) &&
            isolated != Guid.Empty, "CPU preference probe requires an isolated preferences store");
        var preferences = DesktopPreferencesStore.Open();
        var originalCpu = preferences.Read().Preferences.DefaultTerminalCpuBasisPoints;
        const int probeCpu = 175;
        preferences.Update(p => p with { DefaultTerminalCpuBasisPoints = probeCpu });
        try { await CheckNewSessionWithCpuAsync(path, client, probeCpu, token); }
        finally { preferences.Update(p => p with { DefaultTerminalCpuBasisPoints = originalCpu }); }
    }

    private static async Task CheckNewSessionWithCpuAsync(string path, SessionClient client, int expectedCpu,
        CancellationToken token)
    {
        var lifetime = (IClassicDesktopStyleApplicationLifetime)Application.Current!.ApplicationLifetime!;
        var before = lifetime.Windows.ToHashSet();
        var launcher = new TerminalWindow(diagnostic: true);
        try
        {
            launcher.Show();
            await launcher.Controller.StartAsync();
            Click(Named<Button>(launcher, "OpenCommandPalette"));
            var input = Named<TextBox>(launcher, "PaletteInput");
            var results = Named<ListBox>(launcher, "PaletteResults");
            input.Text = "Open session…";
            await WaitAsync(() => input.IsEffectivelyVisible && results.ItemCount == 1, "P1 catalog command", token);
            input.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
            await WaitAsync(() => launcher.GetVisualDescendants().OfType<Button>().Any(item =>
                item.Name == "NewFullSession" && item.IsEffectivelyVisible && item.IsEffectivelyEnabled), "P1 new session", token);
            Click(Named<Button>(launcher, "NewFullSession"));
            await WaitAsync(() => ProbeDialog(launcher, "New session") is not null, "P1 name dialog", token);
            var dialog = ProbeDialog(launcher, "New session")!;
            var name = Named<TextBox>(dialog, "WorkspaceSnapshotName");
            name.Text = "P1 quick start";
            await WaitAsync(() => Named<Button>(dialog, "SaveWorkspaceSnapshot").IsEffectivelyEnabled, "P1 valid name", token);
            Click(Named<Button>(dialog, "SaveWorkspaceSnapshot"));
            TerminalWindow? NewWindow() => lifetime.Windows.OfType<TerminalWindow>().SingleOrDefault(w =>
                w != launcher && !before.Contains(w) && w.IsVisible);
            await WaitAsync(() => NewWindow() is { } w && !w.Controller.Busy && w.Controller.CanWrite &&
                w.CaptureMainWindow()?.Tabs.Length == 1, "P1 one live default shell", token);
            var session = NewWindow()!;
            var entry = WorkspaceStorage.Catalog().List().Single(e => e.Name == name.Text);
            var process = (await client.ListAsync(token)).Single();
            var resources = await session.Controller.ReadResourcesAsync(process.Id, null, null, token);
            Require(resources.LocalCpuBasisPoints.Value == expectedCpu, "New terminal inherits the configured CPU limit on the host");
            var binding = new WorkspaceSessionLink(client.Generation, process.Id);
            Require(entry.WorkspaceId == session.Workspace.Id && session.Workspace.Id != launcher.Workspace.Id &&
                session.Controller.Current?.Id == process.Id && process.ProcessId > 0 &&
                session.CaptureMainWindow()!.Tabs.Single().Root is WorkspacePaneSnapshot pane && pane.Session == binding,
                "P1 exactly one workspace with one screen, pane and PID");

            var sessionTab = Named<Button>(launcher, $"FullSessionTab_{entry.WorkspaceId:N}");
            Require(sessionTab.GetVisualDescendants().OfType<TextBlock>().Any(label => label.Text == entry.Name) &&
                Named<Border>(session, "ScreenRow").IsEffectivelyVisible, "named session tab and single screen row");
            launcher.UpdateLayout();
            PreviewProbe.Capture(launcher, Path.ChangeExtension(path, "session-tabs.png"));
            session.WindowState = WindowState.Minimized;
            await WaitAsync(() => session.WindowState == WindowState.Minimized, "P1 minimized owner", token);
            Click(sessionTab);
            await WaitAsync(() => session.WindowState != WindowState.Minimized && session.Terminal.IsFocused,
                "P1 session tab activates original window", token);
            Require((await client.ListAsync(token)).Single().Id == process.Id && session.Controller.CanWrite,
                "session switching keeps the existing process and writer");

            // A running program makes the close ask. An idle shell would end without a question.
            await session.Terminal.DispatchInputAsync("ping -t 127.0.0.1\r");
            while (await session.Controller.ReadIdleAsync(process.Id) != false) await Task.Delay(50, token);
            async Task AnswerCloseAsync(string answer)
            {
                session.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.W,
                    KeyModifiers = KeyModifiers.Control | KeyModifiers.Shift });
                await WaitAsync(() => ProbeDialog(session, "Close pane?") is not null, "P1 close question", token);
                var prompt = ProbeDialog(session, "Close pane?")!;
                Click(FindButton(prompt, answer));
                await WaitAsync(() => ProbeDialog(session, "Close pane?") is null && !session.ClosingPanes,
                    "P1 close question settled", token);
            }
            await AnswerCloseAsync("Cancel");
            Require(session.Controller.CanWrite && session.Controller.Current?.Id == process.Id &&
                session.CaptureMainWindow()?.Tabs.Length == 1, "P1 cancellation preserves the terminal");
            await AnswerCloseAsync("Move to background");
            await WaitAsync(() => session.Controller.Current is null &&
                session.CaptureMainWindow() is { Tabs.Length: 0 }, "P1 last screen moved to background", token);
            await WaitAsync(() => WorkspaceStorage.Open().Latest(entry.WorkspaceId) is { } saved &&
                saved.Windows.Single().Tabs.Length == 0, "P1 saved layout without the closed screen", token);
            Require((await client.ListAsync(token)).Single() is { Exited: false } live && live.Id == process.Id &&
                live.ProcessId == process.ProcessId, "P1 last screen closed without ending the process");
        }
        finally
        {
            foreach (var window in lifetime.Windows.Where(w => !before.Contains(w)).Reverse().ToArray())
                await CloseAsync(window, "P1 cleanup");
            await CleanupAsync(client);
        }
    }
}
