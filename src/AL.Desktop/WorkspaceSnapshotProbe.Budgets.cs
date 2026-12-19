using Avalonia.Controls;

namespace AL.Desktop;

internal static partial class WorkspaceSnapshotProbe
{
    private static async Task CheckBudgetsAsync(TerminalWindow window, string path, CancellationToken token)
    {
        await window.OpenBudgetsAsync();
        var manager = window.OwnedWindows.OfType<BudgetWindow>().Single();
        try
        {
            var save = Named<Button>(manager, "SaveBudgets");
            var apply = Named<Button>(manager, "ApplyBudgets");
            var status = Named<TextBlock>(manager, "BudgetStatus");
            await WaitAsync(() => save.IsEnabled, "Budget editor loads", token);
            var first = window.CaptureMainWindow()!.Tabs[0].Id;
            Named<TextBox>(manager, "BudgetProject").Text = "AL development";
            Named<TextBox>(manager, "SessionBudget").Text = "32";
            Named<TextBox>(manager, $"ScreenBudget_{first:N}").Text = "2,5";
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
        finally { manager.Close(); }
    }
}
