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
    private static async Task CheckCatalogAsync(SessionClient client, CancellationToken token)
    {
        var lifetime = (IClassicDesktopStyleApplicationLifetime)Application.Current!.ApplicationLifetime!;
        var originalWindows = lifetime.Windows.ToHashSet();
        var originalSessions = await client.ListAsync(token);
        var b = WorkspaceStorage.Catalog().List().Single(entry => entry.Name == "B");
        var store = WorkspaceStorage.Open();
        var snapshot = store.LatestCompatible(b.WorkspaceId)!;
        var link = ((WorkspacePaneSnapshot)snapshot.Windows.Single().Tabs.Single().Root).Session!;
        var writer = originalSessions.Single(session => session.Id == link.SessionId && session.CanWrite);
        var earlier = snapshot with
        {
            Info = snapshot.Info with
            {
                Id = Guid.NewGuid(), WorkspaceId = WorkspaceStorage.LegacyWorkspaceId,
                Name = "Earlier layout", CreatedUtc = DateTimeOffset.UtcNow
            }
        };
        store.Save(earlier);
        var launcher = new TerminalWindow(diagnostic: true);
        Exception? primaryFailure = null;
        try
        {
            launcher.Show();
            await launcher.Controller.StartAsync();
            Require(launcher.Controller.Connected && launcher.Workspace.Id != b.WorkspaceId,
                "catalog launcher connects as a different workspace");
            await WaitAsync(() => launcher.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "OpenCommandPalette"),
                "catalog launcher ready", token);
            Click(Named<Button>(launcher, "OpenCommandPalette"));
            var input = Named<TextBox>(launcher, "PaletteInput");
            var results = Named<ListBox>(launcher, "PaletteResults");
            input.Text = "Browse sessions";
            await WaitAsync(() => input.IsEffectivelyVisible && results.ItemCount == 1, "catalog palette command", token);
            input.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });

            await WaitAsync(() => launcher.GetVisualDescendants().OfType<ListBox>().Any(item =>
                item.Name == "FullSessionList" && item.IsEffectivelyVisible) &&
                launcher.GetVisualDescendants().OfType<Button>().Any(item => item.Name == "ResumeFullSession"),
                "catalog visual tree", token);
            var list = Named<ListBox>(launcher, "FullSessionList");
            var resume = Named<Button>(launcher, "ResumeFullSession");
            var history = Named<Button>(launcher, "FullSessionHistory");
            await WaitAsync(() => list.IsEffectivelyVisible && list.IsEnabled &&
                list.Items.OfType<WorkspaceCatalogEntry>().Any(entry => entry.WorkspaceId == b.WorkspaceId),
                "catalog rows include B", token);
            var entries = list.Items.OfType<WorkspaceCatalogEntry>().ToArray();
            Require(entries.Any(entry => entry.Name == "A") &&
                entries.Any(entry => entry.WorkspaceId == WorkspaceStorage.LegacyWorkspaceId),
                "catalog lists A, B and earlier layouts");
            list.SelectedItem = entries.Single(entry => entry.WorkspaceId == b.WorkspaceId);
            await WaitAsync(() => resume.IsEffectivelyEnabled &&
                Named<TextBlock>(launcher, "FullSessionSummary").Text == "1 screen · 1 saved terminal",
                "catalog B preview", token);
            Click(resume);
            await WaitAsync(() => resume.IsEffectivelyEnabled && FindWorkspace(b.WorkspaceId) is { } view &&
                Panes(view).Count == 1 && Observes(Panes(view)[0], writer),
                "catalog B restores the saved observer", token);
            var restored = FindWorkspace(b.WorkspaceId)!;
            var observed = Panes(restored).Single();
            Require(observed.Controller.Generation == client.Generation && link.OwnerGeneration == client.Generation &&
                FindWorkspace(entries.Single(entry => entry.Name == "A").WorkspaceId) is null,
                "catalog restores only B under the original host owner");

            Click(history);
            await WaitAsync(() => history.IsEffectivelyEnabled && VisibleHistory(restored) is { ItemCount: > 0 },
                "catalog B saved layouts", token);
            Require(VisibleHistory(restored)!.Items.OfType<WorkspaceSnapshotInfo>().All(item => item.WorkspaceId == b.WorkspaceId),
                "catalog B history excludes foreign workspaces");
            Click(resume);
            await WaitAsync(() => resume.IsEffectivelyEnabled && VisibleHistory(restored) is null &&
                observed.Terminal.IsFocused, "catalog repeat resume focuses the existing observer", token);
            Require(ReferenceEquals(FindWorkspace(b.WorkspaceId), restored) && ReferenceEquals(Panes(restored).Single(), observed),
                "repeat resume reuses the same B window and pane");

            var latestBeforeClose = store.LatestCompatible(b.WorkspaceId)!.Info.Id;
            var expectedMode = restored.WindowState == WindowState.Maximized
                ? WorkspaceWindowMode.Normal : WorkspaceWindowMode.Maximized;
            restored.WindowState = expectedMode == WorkspaceWindowMode.Normal ? WindowState.Normal : WindowState.Maximized;
            await CloseAsync(restored, "immediate close before autosave");
            var flushed = store.LatestCompatible(b.WorkspaceId)!;
            Require(flushed.Info.Id != latestBeforeClose && flushed.Info.Kind == WorkspaceSnapshotKind.Automatic &&
                flushed.Windows.Single().Mode == expectedMode &&
                ((WorkspacePaneSnapshot)flushed.Windows.Single().Tabs.Single().Root).Session == link,
                "immediate close persists the last window change and terminal binding");

            list.SelectedItem = entries.Single(entry => entry.WorkspaceId == WorkspaceStorage.LegacyWorkspaceId);
            Click(history);
            await WaitAsync(() => history.IsEffectivelyEnabled && FindWorkspace(WorkspaceStorage.LegacyWorkspaceId) is { } legacy &&
                VisibleHistory(legacy)?.Items.OfType<WorkspaceSnapshotInfo>().Any(item => item == earlier.Info) == true,
                "catalog opens earlier-layout history", token);
            var historyOnly = FindWorkspace(WorkspaceStorage.LegacyWorkspaceId)!;
            Click(resume);
            await WaitAsync(() => resume.IsEffectivelyEnabled && lifetime.Windows.OfType<TerminalWindow>().Any(window =>
                window != historyOnly && window.Workspace.Id == WorkspaceStorage.LegacyWorkspaceId &&
                Panes(window).Count == 1 && Observes(Panes(window)[0], writer)),
                "history-only window does not swallow Resume", token);
            var currentSessions = await client.ListAsync(token);
            Require(currentSessions.Select(session => (session.Id, session.ProcessId, session.Epoch, session.CanWrite))
                .ToHashSet().SetEquals(originalSessions.Select(session => (session.Id, session.ProcessId, session.Epoch, session.CanWrite))),
                "catalog preserves existing processes and writer ownership");
        }
        catch (Exception failure)
        {
            primaryFailure = failure;
            throw;
        }
        finally
        {
            var errors = new List<Exception>();
            foreach (var window in lifetime.Windows.Where(window => !originalWindows.Contains(window)).Reverse().ToArray())
            {
                try { await CloseAsync(window, "catalog probe cleanup"); }
                catch (Exception failure) { errors.Add(failure); }
            }
            if (errors.Count != 0 && primaryFailure is null) throw new AggregateException("Catalog probe cleanup failed.", errors);
            foreach (var failure in errors) Console.Error.WriteLine(failure);
        }

        TerminalWindow? FindWorkspace(Guid id) =>
            lifetime.Windows.OfType<TerminalWindow>().SingleOrDefault(window => window.Workspace.Id == id && window.IsVisible);

        static ListBox? VisibleHistory(Window window) => window.GetVisualDescendants().OfType<ListBox>()
            .FirstOrDefault(list => list.Name == "SavedLayouts" && list.IsEffectivelyVisible);
    }
}
