using AL.Session.Client;
using AL.Session.Contracts;
using AL.Workspaces;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using static AL.Desktop.ProbeSteps;

namespace AL.Desktop;

internal static class SnapshotExpectations
{
    internal const string SavedRunnerMarker = "AL-P4-SAVED-RUNNER-INPUT";

    internal static bool IsOwnerChangedPlaceholder(Pane pane) =>
        pane.IsEffectivelyVisible && !pane.Terminal.CanWrite && pane.Controller.Current is null &&
        pane.Header.GetVisualDescendants().OfType<TextBlock>().Any(label =>
            label.Text == WorkspaceStyle.RestoreOwnerChangedLabel &&
            Equals(ToolTip.GetTip(label), WorkspaceStyle.RestoreOwnerChangedDetail));

    internal static bool HasSavedRunnerMarker(TerminalFrame frame) =>
        frame.Runs.GroupBy(run => run.Row).Any(row =>
            string.Concat(row.OrderBy(run => run.Column).Select(run => run.Text)).Trim() == SavedRunnerMarker);

    internal static void RequireResumedLayout(WorkspaceWindowSnapshot? actual, WorkspaceWindowSnapshot expected, string checkpoint)
    {
        Require(actual is not null && actual.Id == expected.Id && actual.Mode == expected.Mode &&
            actual.ThemeId == expected.ThemeId && actual.ActiveTabId == expected.ActiveTabId &&
            actual.ScreenLayout == expected.ScreenLayout && actual.Tabs.SequenceEqual(expected.Tabs),
            $"{checkpoint} preserves screen and pane IDs, ratios, profiles and focus");
    }
}
