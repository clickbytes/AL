using AL.Workspaces;
using Avalonia.Controls;
using Avalonia.VisualTree;
using static AL.Desktop.ProbeSteps;

namespace AL.Desktop;

internal static partial class WorkspaceSnapshotProbe
{
    private static async Task CheckBudgetsAsync(TerminalWindow window, string path, CancellationToken token)
    {
        var savedLayout = window.CaptureMainWindow()!;
        var saved = WorkspaceStorage.Catalog().Create("Saved budget links");
        var savedTabs = savedLayout.Tabs.Take(3).ToArray();
        var previous = (WorkspacePaneSnapshot)savedTabs[1].Root;
        savedTabs[1] = savedTabs[1] with
        {
            Root = previous with { Session = previous.Session! with { OwnerGeneration = Guid.NewGuid() } }
        };
        var missing = (WorkspacePaneSnapshot)savedTabs[2].Root;
        savedTabs[2] = savedTabs[2] with
        {
            Root = missing with { Session = missing.Session! with { SessionId = Guid.NewGuid() } }
        };
        WorkspaceStorage.Open().Save(new(
            new(Guid.NewGuid(), saved.WorkspaceId, DateTimeOffset.UtcNow, saved.Name,
                WorkspaceSnapshotKind.Named, WorkspaceSnapshot.CurrentSchemaVersion),
            [savedLayout with { ActiveTabId = savedTabs[0].Id, Tabs = savedTabs, ScreenLayout = null }]));

        var projects = WorkspaceStorage.Projects();
        projects.Assign(window.Workspace.Id, projects.Create("AL development").Id);
        await window.OpenBudgetsAsync();
        var manager = window.OwnedWindows.OfType<BudgetWindow>().Single();
        try
        {
            Require(manager.SystemDecorations == SystemDecorations.BorderOnly &&
                Named<Border>(manager, "AlWindowCaption").IsVisible &&
                Named<Button>(manager, "CloseWindow").IsVisible, "Resource manager uses the shared caption");
            var maximize = Named<Button>(manager, "MaximizeWindow");
            Click(maximize);
            Require(manager.WindowState == WindowState.Maximized, "Resource manager maximizes from its caption");
            Click(maximize);
            Require(manager.WindowState == WindowState.Normal, "Resource manager restores from its caption");
            var save = Named<Button>(manager, "SaveBudgets");
            var apply = Named<Button>(manager, "ApplyBudgets");
            var status = Named<TextBlock>(manager, "BudgetStatus");
            await WaitAsync(() => save.IsEnabled || status.Text is { Length: > 0 } message && !message.StartsWith("Reading"), "Budget editor loads", token);
            Require(save.IsEnabled, status.Text ?? "Budget editor unavailable");
            var hostStatus = Named<TextBlock>(manager, "BudgetHostStatus");
            var hostPid = $"Session host PID {window.Controller.OwnerProcessId}";
            Require(window.Controller.OwnerProcessId > 0 &&
                hostStatus.Text == $"{hostPid} · 8 in control · 0 read-only · 0 unavailable · 0 not running here",
                hostStatus.Text ?? "Missing verified host status");
            var first = window.CaptureMainWindow()!.Tabs[0].Id;
            Require(Named<TextBox>(manager, "BudgetProject").Text == "AL development", "The project comes from the catalog");
            Named<TextBox>(manager, "SessionBudget").Text = "32";
            Named<TextBox>(manager, $"ScreenBudget_{first:N}").Text = "2,5";
            var activeId = window.Workspace.Id;
            Click(Named<Button>(manager, "BudgetFilterSaved"));
            manager.UpdateLayout();
            Click(Named<Button>(manager, $"BudgetSession_{saved.WorkspaceId:N}"));
            await WaitAsync(() => save.IsEnabled, "Saved session loads on demand", token);
            Require(!apply.IsEnabled && Named<Button>(manager, "ResumeBudgetSession").IsVisible, "Saved-only session");
            Require(hostStatus.Text == $"{hostPid} · 1 reachable · 1 not running here · 1 unavailable",
                hostStatus.Text ?? "Saved links status");
            Require(savedTabs.All(tab => Named<TextBlock>(manager, $"HostBudget_{tab.Id:N}").Text == "—"),
                "Saved links do not display host caps");
            manager.Width = 720;
            manager.Height = 480;
            await WaitAsync(() => manager.ClientSize.Width <= 720 && manager.ClientSize.Height <= 480, "Compact editor size", token);
            manager.UpdateLayout();
            PreviewProbe.Capture(manager, Path.ChangeExtension(path, "saved-budget.png"));
            manager.Width = 980;
            manager.Height = 760;
            Click(Named<Button>(manager, "BudgetFilterOpen"));
            manager.UpdateLayout();
            Click(Named<Button>(manager, $"BudgetSession_{activeId:N}"));
            await WaitAsync(() => save.IsEnabled, "Return to edited session", token);
            Require(Named<TextBox>(manager, $"ScreenBudget_{first:N}").Text == "2,5" &&
                Named<TextBox>(manager, "SessionBudget").Text == "32", "Draft survives navigation");
            Click(Named<Button>(manager, "BudgetFilterAll"));
            Click(save);
            await WaitAsync(() => save.IsEnabled, "Budget save completed", token);
            Require(status.Text?.StartsWith("Policy saved") == true, status.Text ?? "Policy save failed");
            Require(apply.IsEnabled, Named<TextBlock>(manager, "BudgetPreview").Text ?? "No preview");
            Click(apply);
            await WaitAsync(() => save.IsEnabled, "Host caps verified", token);
            Require(status.Text?.StartsWith("Verified 8 ") == true, status.Text ?? "Apply failed");
            var target = window.LiveBudgets().Single(t => t.Id == window.Workspace.Id);
            foreach (var screen in target.Screens)
            {
                var link = screen.Terminals.Single();
                var member = target.Members[link];
                var reading = await member.Owner.BudgetCpuAsync(link.OwnerGeneration, link.SessionId,
                    member.Epoch, null, () => true, token);
                Require(reading.LocalCpuBasisPoints.Value == (screen.Id == first ? 250 : 400), "Actual CPU share");
            }
            Require(Named<TextBlock>(manager, $"HostBudget_{first:N}").Text == "2.5%", "Updated host column");
            var search = Named<TextBox>(manager, "BudgetSearch");
            search.Text = "AL development";
            await WaitAsync(() => manager.GetVisualDescendants().OfType<Button>()
                .Count(b => b.Name?.StartsWith("BudgetSession_") == true) == 1, "Project search", token);
            search.Text = "";
            await WaitAsync(() => manager.GetVisualDescendants().OfType<Button>()
                .Count(b => b.Name?.StartsWith("BudgetSession_") == true) > 1, "Clear search", token);
            manager.UpdateLayout();
            PreviewProbe.Capture(manager, Path.ChangeExtension(path, "budgets.png"));
            await using var other = await AL.Session.Client.SessionClient.OpenAsync(token);
            var id = target.Screens.Last().Terminals.Single().SessionId;
            var observer = await other.AttachAsync(id, token);
            await other.TakeAsync(id, observer.Epoch, token);
            Named<TextBox>(manager, "SessionBudget").Text = "8";
            Click(apply);
            await WaitAsync(() => save.IsEnabled, "Stale writer rejected", token);
            Require(status.Text?.StartsWith("Stopped. Verified 0 ") == true, "No writes on stale ownership");
            var untouched = await other.ReadResourcesAsync(id, token);
            Require(untouched.LocalCpuBasisPoints.Value == 400, "New writer retains previous cap");
        }
        finally { manager.Close(); if (manager.IsVisible) manager.Close(); }
    }
}
