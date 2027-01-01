using AL.Session.Client;
using AL.Workspaces;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.VisualTree;
using static AL.Desktop.ProbeSteps;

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
        var snapshot = store.Latest(b.WorkspaceId)!;
        var link = ((WorkspacePaneSnapshot)snapshot.Windows.Single().Tabs.Single().Root).Session!;
        var writer = originalSessions.Single(session => session.Id == link.SessionId && session.CanWrite);
        var third = Guid.NewGuid();
        var earlier = snapshot with
        {
            Info = snapshot.Info with
            {
                Id = Guid.NewGuid(), WorkspaceId = third,
                Name = "Earlier layout", CreatedUtc = DateTimeOffset.UtcNow
            }
        };
        store.Save(earlier);
        var launcher = new TerminalWindow(diagnostic: true);
        Exception? primaryFailure = null;
        try
        {
            var (list, resume) = await OpenCatalogAsync(launcher);
            var entries = list.Items.OfType<SessionSummary>().ToArray();
            Require(entries.Any(entry => entry.Name == "A") &&
                entries.Any(entry => entry.Id == third),
                "catalog lists A, B and a third workspace");
            var row = entries.Single(entry => entry.Id == b.WorkspaceId);
            Require(row.State == "1 screen · 1 running", "catalog B row");
            list.SelectedItem = row;
            await WaitAsync(() => resume.IsEffectivelyEnabled &&
                Named<TextBlock>(launcher, "SessionHeading").Text == row.Name, "catalog B details", token);
            Click(resume);
            await WaitAsync(() => FindWorkspace(b.WorkspaceId) is { } view &&
                Panes(view).Count == 1 && Observes(Panes(view)[0], writer) && !lifetime.Windows.Contains(launcher),
                "catalog B restores the saved observer in place of the empty window", token);
            var restored = FindWorkspace(b.WorkspaceId)!;
            var observed = Panes(restored).Single();
            Require(observed.Controller.Generation == client.Generation && link.OwnerGeneration == client.Generation &&
                FindWorkspace(entries.Single(entry => entry.Name == "A").Id) is null,
                "catalog restores only B under the original host owner");

            // Another window finds the open session where it is, and stays.
            launcher = new TerminalWindow(diagnostic: true);
            (list, resume) = await OpenCatalogAsync(launcher);
            list.SelectedItem = list.Items.OfType<SessionSummary>().Single(entry => entry.Id == b.WorkspaceId);
            await WaitAsync(() => resume.IsEffectivelyEnabled &&
                Named<TextBlock>(launcher, "SessionHeading").Text == row.Name, "catalog B details in another window", token);
            Click(resume);
            await WaitAsync(() => resume.IsEffectivelyEnabled && observed.Terminal.IsFocused,
                "catalog repeat open focuses the existing observer", token);
            Require(ReferenceEquals(FindWorkspace(b.WorkspaceId), restored) && ReferenceEquals(Panes(restored).Single(), observed) &&
                lifetime.Windows.Contains(launcher),
                "repeat open reuses the same B window and pane");

            var latestBeforeClose = store.Latest(b.WorkspaceId)!.Info.Id;
            var expectedMode = restored.WindowState == WindowState.Maximized
                ? WorkspaceWindowMode.Normal : WorkspaceWindowMode.Maximized;
            restored.WindowState = expectedMode == WorkspaceWindowMode.Normal ? WindowState.Normal : WindowState.Maximized;
            await CloseAsync(restored, "immediate close before autosave");
            var flushed = store.Latest(b.WorkspaceId)!;
            Require(flushed.Info.Id != latestBeforeClose && flushed.Info.Kind == WorkspaceSnapshotKind.Automatic &&
                flushed.Windows.Single().Mode == expectedMode &&
                ((WorkspacePaneSnapshot)flushed.Windows.Single().Tabs.Single().Root).Session == link,
                "immediate close persists the last window change and terminal binding");

            list.SelectedItem = list.Items.OfType<SessionSummary>().Single(entry => entry.Id == third);
            await WaitAsync(() => VisibleLayouts(launcher)?.Items.OfType<WorkspaceSnapshotInfo>()
                .Any(item => item == earlier.Info) == true, "catalog lists the earlier layout", token);
            Require(VisibleLayouts(launcher)!.Items.OfType<WorkspaceSnapshotInfo>().All(item => item.WorkspaceId == third),
                "catalog layouts exclude foreign workspaces");
            await WaitAsync(() => Named<Button>(launcher, "RestoreLayout").IsEffectivelyEnabled, "earlier layout preview", token);
            Click(Named<Button>(launcher, "RestoreLayout"));
            await WaitAsync(() => lifetime.Windows.OfType<TerminalWindow>().Any(window => window.Workspace.Id == third &&
                Panes(window).Count == 1 && Observes(Panes(window)[0], writer)),
                "restore opens a session that had no window", token);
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

        async Task<(ListBox List, Button Resume)> OpenCatalogAsync(TerminalWindow window)
        {
            window.Show();
            await window.Controller.StartAsync();
            Require(window.Controller.Connected && window.Workspace.Id != b.WorkspaceId,
                "catalog launcher connects as a different workspace");
            await WaitAsync(() => window.GetVisualDescendants().OfType<Button>().Any(b => b.Name == "OpenCommandPalette"),
                "catalog launcher ready", token);
            Click(Named<Button>(window, "OpenCommandPalette"));
            var input = Named<TextBox>(window, "PaletteInput");
            var results = Named<ListBox>(window, "PaletteResults");
            input.Text = "Open session…";
            await WaitAsync(() => input.IsEffectivelyVisible && results.ItemCount == 1, "catalog palette command", token);
            input.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });

            await WaitAsync(() => window.GetVisualDescendants().OfType<ListBox>().Any(item =>
                item.Name == "FullSessionList" && item.IsEffectivelyVisible) &&
                window.GetVisualDescendants().OfType<Button>().Any(item => item.Name == "ResumeFullSession"),
                "catalog visual tree", token);
            var rows = Named<ListBox>(window, "FullSessionList");
            await WaitAsync(() => rows.IsEffectivelyVisible &&
                rows.Items.OfType<SessionSummary>().Any(entry => entry.Id == b.WorkspaceId),
                "catalog rows include B", token);
            return (rows, Named<Button>(window, "ResumeFullSession"));
        }

        TerminalWindow? FindWorkspace(Guid id) =>
            lifetime.Windows.OfType<TerminalWindow>().SingleOrDefault(window => window.Workspace.Id == id && window.IsVisible);

        static ListBox? VisibleLayouts(Window window) => window.GetVisualDescendants().OfType<ListBox>()
            .FirstOrDefault(list => list.Name == "SavedLayouts" && list.IsEffectivelyVisible);
    }
}
