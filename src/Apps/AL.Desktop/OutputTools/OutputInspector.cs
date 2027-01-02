using AL.Session.Contracts;

namespace AL.Desktop;

internal sealed class OutputInspector(IActivePane active, IPanes panes, INotices notices, IDialogs dialogs,
    IActivity activity, WorkspaceToolHost pages, Func<Guid, Guid, string> paneLabel,
    Func<SessionController, string?> remoteBlocker, Func<TerminalLocation, Task> preview,
    Func<Func<bool>> captureComparison)
{
    private sealed record CompareSource(string Label, Guid? Pane = null, OverviewTarget? Target = null)
    {
        public override string ToString() => Label;
    }

    internal async Task CompareOutputAsync()
    {
        var allowed = captureComparison();
        if (!allowed()) return;
        var owner = active.Controller;
        if (pages.IsVisible || owner.Frame is null || owner.Current is null) { notices.Refuse("Open a live terminal first."); return; }
        var paneCurrent = active.Capture();
        bool current() => allowed() && paneCurrent();
        var sources = new List<CompareSource> { new("Last two completed commands") };
        if (panes.DisplayedScreen is Guid screen && panes.ActiveLayout is { } layout)
        {
            foreach (var pane in layout.Panes)
            {
                var other = panes.Views.GetValueOrDefault(pane.PaneId)?.Controller;
                if (other is null || other == owner || other.Frame is null || other.Current is not { Exited: false } session) continue;
                sources.Add(new(paneLabel(screen, pane.PaneId), pane.PaneId, new(other.Generation, session)));
            }
        }

        var source = sources.Count == 1 ? sources[0] :
            await OutputDialog.ChooseAsync(dialogs, "Compare output", "Compare", sources, item => item.Pane is null
                ? "Compare the rows between the last three shell prompts. The prompt rows are omitted."
                : $"Compare the last {OutputRows.Limit} loaded rows of this terminal with the selected pane.");
        if (source is null) return;
        if (!current()) { notices.Refuse(CommandAvailability.Outdated); return; }

        string description;
        OutputDifference result;
        using var comparing = activity.Begin("Comparing terminal output…");
        if (source.Pane is { } paneId)
        {
            bool OtherCurrent()
            {
                var other = panes.Views.GetValueOrDefault(paneId)?.Controller;
                return panes.ActiveLayout?.Panes.Any(p => p.PaneId == paneId) == true && other is not null &&
                    source.Target?.Matches(other.Generation, other.Current) == true;
            }
            var otherView = panes.Views.GetValueOrDefault(paneId)?.Latest();
            if (!OtherCurrent() || otherView?.SearchFrame is not { } right || active.Terminal.SearchFrame is not { } left)
            {
                notices.Refuse(CommandAvailability.Outdated);
                return;
            }
            (description, result) = await Task.Run(() =>
            {
                var before = OutputRows.Recent(left);
                var after = OutputRows.Recent(right);
                string Count(TerminalFrame frame, string[] rows) => OutputRows.Count(frame) > OutputRows.Limit
                    ? $"{rows.Length} rows, limited to last {OutputRows.Limit}" : $"{rows.Length} rows";
                return ($"Active terminal ({Count(left, before)}) → {source.Label} ({Count(right, after)})",
                    OutputDifference.Compare(before, after));
            });
            if (!OtherCurrent()) { notices.Refuse(CommandAvailability.Outdated); return; }
        }
        else
        {
            var marks = await owner.ReadPromptsAsync();
            if (!current() || owner.Frame is not { } frame) { notices.Refuse(CommandAvailability.Outdated); return; }
            var output = await OutputRows.ReadCommandsAsync(frame, marks, owner.ReadHistoryAsync, current);
            if (!current()) { notices.Refuse(CommandAvailability.Outdated); return; }
            if (output is not { } pair)
            {
                notices.Refuse($"Need three prompt marks in retained output, with at most {OutputRows.Limit} rows between them. Wait for output to settle and try again.");
                return;
            }
            description = "Previous → Latest  ·  Between prompt marks, excluding prompt rows";
            result = await Task.Run(() => OutputDifference.Compare(pair.Previous, pair.Latest));
        }
        if (!current()) { notices.Refuse(CommandAvailability.Outdated); return; }
        comparing.Dispose();
        await OutputDialog.ShowDifferenceAsync(dialogs, description, result);
    }

    internal async Task ShowDiagnosticsAsync()
    {
        var view = active.Terminal;
        if (pages.IsVisible || view.SearchFrame is null) { notices.Refuse("Open terminal output first."); return; }
        var current = active.Capture();
        using var reading = activity.Begin("Reading terminal diagnostics…");
        var items = await view.ReadOutputDiagnosticsAsync();
        reading.Dispose();
        if (!current()) { notices.Refuse(CommandAvailability.Outdated); return; }
        if (items.Count == 0)
        {
            notices.Post("No source diagnostics on this screen or in the rows just above it.", NoticeSeverity.Information);
            return;
        }

        var selected = await OutputDialog.ChooseAsync(dialogs, "Source diagnostics", "Preview", items,
            item => $"{item.Location.Display}\n{item.Message}", remoteBlocker(active.Controller));
        if (selected is null) return;
        if (!current() || active.Terminal != view) { notices.Refuse(CommandAvailability.Outdated); return; }
        await preview(selected.Location);
    }
}
